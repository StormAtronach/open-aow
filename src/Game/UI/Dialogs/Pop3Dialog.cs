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
    // InitializeComponent sets every layout member before the module runs.
    public Window Window { get; private set; } = null!;
    public ListBox FoundEmailGamesList { get; private set; } = null!;
    public Panel ExitPanel { get; private set; } = null!;
    public Panel StartExitPanel { get; private set; } = null!;
    public Edit LocalEmailAddressEdit { get; private set; } = null!;
    public Label AttachmentDirectoryLabel { get; private set; } = null!;

    private int _checkDelay;
    private readonly HashSet<string> _reportedStaged = [with(HostNameComparer.OrdinalIgnoreCase)];
    private readonly HashSet<string> _reportedFailures = [with(HostNameComparer.OrdinalIgnoreCase)];
    private readonly Dictionary<string, FileStamp> _refusedMoves = [with(HostNameComparer.OrdinalIgnoreCase)];
    private readonly Dictionary<string, RejectedAttachment> _notTurns = [with(OrdinalTextComparer.Instance)];

    // The identity of one attachment at one poll, from the entry FindEntries reports.
    private readonly record struct FileStamp(int Size, DateTime Modified);

    // A file that was no turn, or a turn this game does not take yet. The path key is form C and
    // ordinal, so two names that differ only in case stay two files. DependsOnGame is set when the
    // address or the stored day is what rejected the file. ResetSearch clears this memory.
    private readonly record struct RejectedAttachment(FileStamp Stamp, bool DependsOnGame, string GameKey);

    // AoWPOP3Dlg.pas:64
    public void ResetSearch()
    {
        _checkDelay = 30;
        _reportedStaged.Clear();
        _reportedFailures.Clear();
        _refusedMoves.Clear();
        _notTurns.Clear();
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
    // left, until ResetSearch or a changed file at that name, and counts 0. A file that is no
    // turn is not copied. It is remembered by path, length and last change time, and a later poll
    // skips it until one of those changes. A turn of another game, and a turn that is not due yet,
    // are read again when the local address or the stored games change. ResetSearch clears the
    // memory, so opening the window again reads each file once more.
    public int CheckAttachments()
    {
        int result = 0;
        if (AttachmentFolder() is not { } folder)
        {
            _refusedMoves.Clear();
            _notTurns.Clear();
            return result;
        }

        {
            string emailIn = $"{UI.Engine.StartupDirectory}EmailIn\\";
            // FindFirst with faDirectory also lists directories, and CreateFile cannot open one.
            IReadOnlyList<RtlFileEntry> entries = RtlHost.Files.FindEntries($"{folder}\\*.asg", attributes: DelphiFiles.faDirectory);
            HashSet<string> presentNames = [with(HostNameComparer.OrdinalIgnoreCase)];
            HashSet<string> presentKeys = [with(OrdinalTextComparer.Instance)];
            foreach (RtlFileEntry entry in entries)
            {
                if ((entry.Attribute & DelphiFiles.faDirectory) == 0)
                {
                    string present = $"{folder}\\{entry.Name}";
                    _ = presentNames.Add(present);
                    _ = presentKeys.Add(PhysicalFileSystem.FormC(present));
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

            staleNames.Clear();
            foreach (string remembered in _notTurns.Keys)
            {
                if (!presentKeys.Contains(remembered))
                {
                    staleNames.Add(remembered);
                }
            }

            foreach (string staleName in staleNames)
            {
                _ = _notTurns.Remove(staleName);
            }

            string gameKey = UI.Engine.EmailGames.IncomingDecisionKey();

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

                string key = PhysicalFileSystem.FormC(name);
                if (_notTurns.TryGetValue(key, out RejectedAttachment rejected)
                    && rejected.Stamp == stamp
                    && (!rejected.DependsOnGame || OrdinalTextComparer.Instance.Equals(rejected.GameKey, y: gameKey)))
                {
                    continue;
                }

                if (ReadAttachment(name, stamp: stamp) is not { } bytes)
                {
                    _ = _notTurns.Remove(key);
                    continue;
                }

                IncomingMail mail = UI.Engine.EmailGames.ValidateIncomingGame(
                    bytes,
                    fileName: name,
                    destination: "",
                    onFailure: error => LogFailureOnce(name, error: error, location: nameof(EmailGameControl.ValidateIncomingGame)));
                if (RtlHost.Files.LastWriteTime(name) != stamp.Modified)
                {
                    // The file changed while it was read, so this poll does not keep the answer.
                    _ = _notTurns.Remove(key);
                    continue;
                }

                if (IsEmpty(mail.Destination))
                {
                    if (mail.Rejection is IncomingRejection.File or IncomingRejection.Game)
                    {
                        _notTurns[key] = new RejectedAttachment(Stamp: stamp, DependsOnGame: mail.Rejection == IncomingRejection.Game, GameKey: gameKey);
                    }
                    else
                    {
                        _ = _notTurns.Remove(key);
                    }

                    continue;
                }

                _ = _notTurns.Remove(key);
                if (MoveAttachment(name, staged: staged, stamp: stamp, bytes: bytes, destination: mail.Destination) is { } destinationName)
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
    // writing (AoWPOP3Dlg.pas:101), which also skips a read-only file. The caller already holds
    // the bytes of that read, and those bytes were checked. They go to a staged copy in EmailIn,
    // and the copy becomes the turn file. The original is deleted
    // before the staged copy takes its name, so a folder that refuses the delete leaves the file
    // where it was and nothing in EmailIn. A failed rename writes the bytes back. When that write
    // fails too, the staged copy moves to a kept name staging never uses (or stays if that rename
    // also fails) and the player is told where it is. A refused delete, and a refused move into
    // EmailIn that the write-back undoes, record the stamp the attachment sits at, so the next
    // poll skips it. The name of the turn file in EmailIn is the result, or null when nothing moved.
    private string? MoveAttachment(string name, string staged, FileStamp stamp, byte[] bytes, string destination)
    {
        IFileSystem files = RtlHost.Files;
        // A shipped file is not the player's, and the game never deletes it. The caller already
        // read the bytes and found a destination, so this writes the staged copy and moves it.
        if (files.Layer(name) == "root" || !WriteStaged(staged, bytes: bytes))
        {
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

    // Opens the attachment for reading and writing while other readers are allowed.
    // ShareDenyWrite is FileShare.Read, so a writer is refused and a reader is not.
    // The bytes are kept only when the read returns the listed length and the last change
    // time is the same after the handle closes. A listed size above 128 MiB, a negative
    // listed size, a file that is still being written, and any failed read are left for the next poll.
    private byte[]? ReadAttachment(string name, FileStamp stamp)
    {
        if ((uint)stamp.Size > MaximumAttachmentBytes)
        {
            LogFailureOnce(name, error: new IOException($"The attachment lists {stamp.Size.ToString(CultureInfo.InvariantCulture)} bytes, past {MaximumAttachmentBytes.ToString(CultureInfo.InvariantCulture)}."));
            return null;
        }

        byte[] bytes;
        try
        {
            using Stream stream = RtlHost.Files.Open(name, mode: FileOpenMode.ReadWrite | FileOpenMode.ShareDenyWrite);
            bytes = new byte[stamp.Size];
            int read = 0;
            while (read < bytes.Length)
            {
                int count = stream.Read(bytes, offset: read, count: bytes.Length - read);
                if (count == 0)
                {
                    return null;
                }

                read += count;
            }

            if (stream.CanSeek)
            {
                if (stream.Length != stamp.Size)
                {
                    return null;
                }
            }
            else if (stream.ReadByte() >= 0)
            {
                return null;
            }
        }
        catch (Exception error)
        {
            LogFailureOnce(name, error: error);
            return null;
        }

        return RtlHost.Files.LastWriteTime(name) == stamp.Modified ? bytes : null;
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

    // The same ceiling as FormatLimits.DecompressedBytes (item k671). A listed size above it,
    // and a size the directory entry stores as a negative int, is not allocated.
    private const int MaximumAttachmentBytes = 128 * 1_024 * 1_024;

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
            FileLogRecord? previousFailure = FileBoundary.LastFailure;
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
