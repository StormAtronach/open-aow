#nullable disable warnings
using System.Globalization;
using System.Runtime.CompilerServices;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Saves;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Rtl;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiPaths;
using static Aow.Rtl.DelphiStrings;

namespace Aow.Game.UI.Dialogs;

public sealed partial class Pop3Dialog(UIContext ui) : UIModule(ui)
{
    public Window Window { get; private set; }
    public ListBox FoundEmailGamesList { get; private set; }
    public Panel ExitPanel { get; private set; }
    public Panel StartExitPanel { get; private set; }
    public Edit LocalEmailAddressEdit { get; private set; }
    public Label AttachmentDirectoryLabel { get; private set; }

    private int _checkDelay;
    private readonly HashSet<string> _reportedStaged = [with(HostNameComparer.OrdinalIgnoreCase)];
    private readonly HashSet<string> _reportedFailures = [with(HostNameComparer.OrdinalIgnoreCase)];
    private readonly Dictionary<string, FileStamp> _refusedMoves = [with(HostNameComparer.OrdinalIgnoreCase)];

    // The identity of one attachment at one poll, from the entry FindEntries reports.
    private readonly record struct FileStamp(int Size, DateTime Modified);

    // AoWPOP3Dlg.pas:64
    public void ResetSearch()
    {
        _checkDelay = 30;
        _reportedStaged.Clear();
        _reportedFailures.Clear();
        _refusedMoves.Clear();
        FoundEmailGamesList.Items.Clear();
        ExitPanel.Visible = true;
        StartExitPanel.Visible = false;
    }

    // AoWPOP3Dlg.pas:73
    public void UpdateSelection()
    {
        if (FoundEmailGamesList.Items.Count != 0 && FoundEmailGamesList.Selected != -1)
        {
            StartExitPanel.Visible = true;
            ExitPanel.Visible = false;
        }
        else
        {
            StartExitPanel.Visible = false;
            ExitPanel.Visible = true;
        }
    }

    // AoWPOP3Dlg.pas:87. Moves each received turn file of the local player from the attachment
    // folder to EmailIn, lists it, and counts it. No folder, a folder outside the user directory
    // (ShowDialog says so) and a folder with no turn file count 0. An attachment whose staged
    // copy already exists is skipped, logged and shown once per dialog opening, and counts 0.
    // An attachment whose move the file service refused is skipped at the stamp the refusal
    // left, until ResetSearch or a changed file at that name, and counts 0.
    public int CheckAttachments()
    {
        int result = 0;
        if (AttachmentFolder() is not { } folder)
        {
            _refusedMoves.Clear();
            return result;
        }

        {
            string emailIn = $"{UI.Engine.StartupDirectory}EmailIn\\";
            // FindFirst with faDirectory also lists directories, and CreateFile cannot open one.
            IReadOnlyList<RtlFileEntry> entries = RtlHost.Files.FindEntries($"{folder}\\*.asg", attributes: DelphiFiles.faDirectory);
            HashSet<string> presentNames = [with(HostNameComparer.OrdinalIgnoreCase)];
            foreach (RtlFileEntry entry in entries)
            {
                if ((entry.Attribute & DelphiFiles.faDirectory) == 0)
                {
                    _ = presentNames.Add($"{folder}\\{entry.Name}");
                }
            }

            List<string> staleNames = [];
            foreach (string refusedName in _refusedMoves.Keys)
            {
                if (!presentNames.Contains(refusedName))
                {
                    staleNames.Add(refusedName);
                }
            }

            foreach (string staleName in staleNames)
            {
                _ = _refusedMoves.Remove(staleName);
            }

            foreach (RtlFileEntry entry in entries)
            {
                if ((entry.Attribute & DelphiFiles.faDirectory) != 0)
                {
                    continue;
                }

                string name = $"{folder}\\{entry.Name}";
                FileStamp stamp = new(Size: entry.Size, Modified: entry.Modified);
                if (_refusedMoves.TryGetValue(name, out FileStamp refused))
                {
                    if (refused == stamp)
                    {
                        continue;
                    }

                    _ = _refusedMoves.Remove(name);
                    _ = _reportedFailures.Remove(name);
                }

                string staged = $"{emailIn}{entry.Name}{StagingSuffix}";
                if (RtlHost.Files.FileExists(staged))
                {
                    if (_reportedStaged.Add(staged))
                    {
                        string text = string.Format(
                            CultureInfo.InvariantCulture,
                            format: StagedCopyExistsFormat,
                            arg0: RtlHost.Files.HostPath(staged),
                            arg1: RtlHost.Files.HostPath(name));
                        HostLog.Error(RtlHost.Logger, text: text);
                        LegacyApplication.ShowMessage(text);
                    }

                    continue;
                }

                if (MoveAttachment(name, staged: staged, stamp: stamp) is { } destinationName)
                {
                    if (FoundEmailGamesList.Items.IndexOf(destinationName) == -1)
                    {
                        _ = FoundEmailGamesList.Items.Add(destinationName);
                    }

                    result++;
                }
            }
        }

        return result;
    }

    // One move, whole or not at all. The original skips a file it cannot open for reading and
    // writing with no sharing (AoWPOP3Dlg.pas:101), which also skips a read-only file. The port
    // opens the file the same way and reads it once. Those bytes go to a staged copy in EmailIn,
    // the validation reads that copy, and the copy becomes the turn file. The original is deleted
    // before the staged copy takes its name, so a folder that refuses the delete leaves the file
    // where it was and nothing in EmailIn. A failed rename writes the bytes back. When that write
    // fails too, the staged copy moves to a kept name staging never uses (or stays if that rename
    // also fails) and the player is told where it is. A refused delete, and a refused move into
    // EmailIn that the write-back undoes, record the stamp the attachment sits at, so the next
    // poll skips it. The name of the turn file in EmailIn is the result, or null when nothing moved.
    private string? MoveAttachment(string name, string staged, FileStamp stamp)
    {
        IFileSystem files = RtlHost.Files;
        // A shipped file is not the player's, and the game never deletes it.
        if (files.Layer(name) == "root" || ReadAttachment(name) is not { } bytes || !WriteStaged(staged, bytes: bytes))
        {
            return null;
        }

        string destination = UI.Engine.EmailGames.ValidateIncomingGame(
            staged,
            destination: "",
            onFailure: error => LogFailureOnce(staged, error: error, location: nameof(EmailGameControl.ValidateIncomingGame)));
        if (IsEmpty(destination))
        {
            Discard(staged);
            return null;
        }

        if (!files.DeleteFile(name))
        {
            _refusedMoves[name] = stamp;
            Discard(staged);
            return null;
        }

        if (!files.ReplaceFile(staged, target: destination))
        {
            if (Restore(name, bytes: bytes))
            {
                if (files.LastWriteTime(name) is { } restoredModified)
                {
                    _refusedMoves[name] = new FileStamp(Size: bytes.Length, Modified: restoredModified);
                }

                Discard(staged);
            }
            else
            {
                ReportKeptCopy(KeepStaged(staged, destination: destination));
            }

            return null;
        }

        return ExtractFileName(destination);
    }

    private byte[]? ReadAttachment(string name)
    {
        try
        {
            using Stream stream = RtlHost.Files.Open(name, mode: FileOpenMode.ReadWrite | FileOpenMode.ShareDenyWrite);
            using MemoryStream memory = new();
            stream.CopyTo(memory);
            return memory.ToArray();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            LogFailureOnce(name, error: error);
            return null;
        }
    }

    private bool WriteStaged(string staged, byte[] bytes)
    {
        try
        {
            using Stream stream = RtlHost.Files.Open(staged, mode: FileOpenMode.Create);
            stream.Write(bytes);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            LogFailureOnce(staged, error: error);
            Discard(staged);
            return false;
        }
    }

    // Logs each attachment failure once per dialog opening so polling does not repeat stack traces.
    private void LogFailureOnce(string path, Exception error, [CallerMemberName] string location = "")
    {
        if (_reportedFailures.Add(path))
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error, location: location);
        }
    }

    private static void Discard(string staged)
    {
        if (RtlHost.Files.FileExists(staged))
        {
            _ = RtlHost.Files.DeleteFile(staged);
        }
    }

    // The delete went through and the turn file did not take its place in EmailIn, so the bytes
    // go back where the mail program saved them. The result says whether that write landed.
    private static bool Restore(string name, byte[] bytes)
    {
        try
        {
            FileBoundary.Replace(RtlHost.Files, fileName: name, bytes: bytes);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            return false;
        }
    }

    // Moves the staged copy to a name staging never uses, picking a free number when that name
    // exists. If the rename fails too, the staged copy stays where it is.
    private static string KeepStaged(string staged, string destination)
    {
        IFileSystem files = RtlHost.Files;
        string stem = ChangeFileExt(destination, extension: "");
        string candidate = $"{stem}.kept.asg";
        for (int suffix = 2; files.FileExists(candidate) || files.DirectoryExists(candidate); suffix++)
        {
            candidate = $"{stem}.kept.{suffix.ToString(CultureInfo.InvariantCulture)}.asg";
        }

        return files.RenameFile(staged, target: candidate) ? candidate : staged;
    }

    // The kept copy is the only turn file left. The log and the message both name its host path.
    private static void ReportKeptCopy(string kept)
    {
        string text = string.Format(CultureInfo.InvariantCulture, format: KeptTurnFileFormat, arg0: RtlHost.Files.HostPath(kept));
        HostLog.Error(RtlHost.Logger, text: text);
        LegacyApplication.ShowMessage(text);
    }

    // The game path of the attachment folder. The folder lies inside the user directory, given by
    // its host path or relative to the user directory (platform.md section 9). An empty setting,
    // any other folder and a name the file service refuses give null.
    private string? AttachmentFolder()
    {
        string setting = UI.Engine.Registry.GetAttachmentDirectory();
        return IsEmpty(setting) ? null : RtlHost.Files.UserFolder(setting);
    }

    // The message for an attachment folder Check E-mail cannot use. It names the user directory
    // and how to set the folder.
    public string AttachmentFolderText()
        => string.Format(CultureInfo.InvariantCulture, format: AttachmentFolderFormat, arg0: RtlHost.Files.UserDirectory ?? RtlHost.Files.HostPath(UI.Engine.StartupDirectory));

    public const string AttachmentFolderFormat = "Check E-mail reads turn files only from a folder inside the user directory {0}. In the e-mail settings, set the attachment directory to a folder there, for example Attachments, and let your mail program save turn attachments into that folder.";

    public const string KeptTurnFileFormat = "Check E-mail did not finish moving the turn file. The copy is still at {0}.";

    private const string StagingSuffix = ".openaow-incoming";

    private const string StagedCopyExistsFormat = "Check E-mail skipped {1} because an earlier copy is still at {0}. Move that file out of EmailIn to receive {1}.";

    // AoWPOP3Dlg.pas:121
    public void ShowDialog()
    {
        ResetSearch();
        string localEmailAddress = UI.Engine.Registry.GetLocalEmailAddress();
        LocalEmailAddressEdit.Text = localEmailAddress;
        // The label names the folder where the player finds it (platform.md section 9).
        string? folder = AttachmentFolder();
        string attachmentDirectory = folder is null ? UI.Engine.Registry.GetAttachmentDirectory() : RtlHost.Files.HostPath(folder);
        string format = AbilityRules.Format(UI.Engine.TranslateResourceString(s_attachmentDirectoryFormat), arguments: [attachmentDirectory]);
        AttachmentDirectoryLabel.Text = $"({format})";
        if (folder is null)
        {
            LegacyApplication.ShowMessage(AttachmentFolderText());
        }

        Window.Visible = true;
    }

    // AoWPOP3Dlg.pas:130
    public void CancelButtonClick() => Window.Visible = false;

    // AoWPOP3Dlg.pas:135
    public void DlgUpdate()
    {
        _checkDelay -= 1;
        if (_checkDelay < 0)
        {
            _checkDelay = UI.Engine.Registry.GetCheckEmailFrequency() * 30 * 60;
            if (_checkDelay < 30)
            {
                _checkDelay = 30;
            }

            // { Original overrides the configured interval. }
            _checkDelay = 150;
        }

        switch (_checkDelay)
        {
            case 25:
                _ = CheckAttachments();
                break;
            default:
                break;
        }
    }

    // AoWPOP3Dlg.pas:147
    public void ExitBtnClick() => Window.Visible = false;

    // AoWPOP3Dlg.pas:152
    public void FoundEmailGamesChange() => UpdateSelection();

    // AoWPOP3Dlg.pas:157
    public void StartBtnClick()
    {
        if (FoundEmailGamesList.Selected != -1)
        {
            string item = FoundEmailGamesList.Items[FoundEmailGamesList.Selected];
            string name = $"{UI.Engine.StartupDirectory}EmailIn\\{item}";
            FileLogRecord previousFailure = FileBoundary.LastFailure;
            if (General.LoadGame(UI.General, name))
            {
                General.StartGame(UI.General);
            }
            else
            {
                UI.FileDialogWindow.PresentLoadFailure(name, previousFailure: previousFailure);
            }
        }
    }

    // AoWPOP3Dlg.pas:166
    public void DlgKeyDown(in int key, ShiftStates shift)
    {
        if (key == 27)
        {
            Window.Visible = false;
        }
    }

    private static readonly string s_attachmentDirectoryFormat = "Attachment directory: %s";
}
