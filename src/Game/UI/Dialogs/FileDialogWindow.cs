#nullable disable warnings
// Translated from AoWFileDialog.pas.
using System.Globalization;
using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Formats.Tree;

using Aow.Game.Audio;

using Aow.Game.Draw;
using Aow.Game.Draw.Images;

using Aow.Game.Events;
using Aow.Game.Host;

using Aow.Game.Magic.Abilities;

using Aow.Game.Saves;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Game.World.Map;

using Aow.Rtl;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiDateTime;
using static Aow.Rtl.DelphiPaths;
using static Aow.Rtl.DelphiStrings;
using static Aow.Rtl.DelphiTextCompare;

namespace Aow.Game.UI.Dialogs;

// directory, last filename, save event, done callback, dialog mode
public sealed partial class FileDialogWindow(UIContext ui) : UIModule(ui)
{
    public Window Window { get; private set; }
    public Button OpenButton { get; private set; }
    public Label TitleLabel { get; private set; }
    public ListBox<FileTime> FileList { get; set; }
    public Edit FileNameEdit { get; set; }
    public ComboBox DriveComboBox { get; private set; }
    public Label SavedPlayersLabel { get; set; }
    public Label SavedSizeLabel { get; set; }
    public Label SavedTownsLabel { get; set; }
    public Label SavedTurnsLabel { get; set; }
    public Label ScenarioPlayersLabel { get; set; }
    public Label ScenarioSizeLabel { get; set; }
    public Label ScenarioTownsLabel { get; set; }
    public Panel NewPanel { get; private set; }
    public ListBox<FileTime> SaveList { get; set; }
    public Edit SaveFileNameEdit { get; set; }
    public Panel SavePanel { get; private set; }
    public ListBox<FileTime> DateList { get; set; }
    public Edit PathEdit { get; set; }
    public Panel SaveListFrame { get; private set; }
    public VerticalScrollBar SaveScrollBar { get; private set; }

    public string Directory { get; set; } = "";
    public string LastFileName { get; set; } = "";

    // ReadName joins original and own extensions before the file service resolves the stored
    // spelling. A refused name compares as a different file and the load goes on.
    private static bool SameFile(string first, string second)
    {
        try
        {
            return PhysicalFileSystem.SamePath(RtlHost.Files, first: FileBoundary.ReadName(first), second: FileBoundary.ReadName(second));
        }
        catch (Exception error) when (error is ArgumentException or UnauthorizedAccessException or NotSupportedException or PathTooLongException or IOException)
        {
            _ = error;
            return false;
        }
    }

    private SaveGameEventLog? _saveEvent;
    private ExecuteDoneEvent? _done;
    private StrategicMap _attemptMap;
    private WorldMapCampaign _attemptCampaign;
    private GameMap _attemptStartedMap;
    private List<DroppedObject> _attemptDrops;
    private bool _attemptIsCampaign;
    private long _attemptLength;
    private string _attemptName;
    private long _attemptStampTicks;
    private bool _attemptStamped;
    private List<Label> _saveErrorRows;
    private List<Label> _scenarioErrorRows;

    // is the data pointer of FDone
    public int Mode { get; set; }

    // AoWFileDialog.pas:175
    // 0 load, 1 save, 2 select map
    public void FinishDialog()
    {
        ExecuteDoneEvent? done = _done;
        SaveGameEventLog? eventValue = _saveEvent;
        _done = null;
        _saveEvent = null;
        done?.Invoke(eventValue);

        _ = (eventValue?.Release());
    }

    // AoWFileDialog.pas:132
    public void ExitForLoad(ExitGameMode mode, bool success)
    {
        if (success)
        {
            GameHost.DeferredSetupAction = 2;
        }
        else
        {
            ReleaseAttempt();
        }
    }

    // AoWFileDialog.pas:137
    // The attempt that can fail runs first and installs nothing. A refusal shows the error and
    // leaves the map, the campaign and ExitPending as they were. The deferred load compares the
    // file length and the last write time, and a mismatch prepares again, which can refuse and
    // keep the installed game. A success closes the current game and loads. A map load reads the
    // file again after that success.
    public void LoadSelectedGame(string name)
    {
        if (DocumentKind.CampaignSave.HasExtension(ExtractFileExt(name)))
        {
            if (UI.Engine.Demo)
            {
                return;
            }

            if (!AttemptMatches(name, campaign: true) && !TryPrepareCampaign(name))
            {
                return;
            }

            InstallPreparedCampaign(name);
            return;
        }

        if (!AttemptMatches(name, campaign: false) && !TryPrepareMap(name))
        {
            return;
        }

        InstallPreparedMap(name);
    }

    private void PresentFileError(string text)
    {
        if (UI.MessageDialog is MessageDialog dialog && dialog.MessageMemo != null && dialog.Window != null && dialog.OKPanel != null)
        {
            MessageDialog.ResetMessageDialog(dialog);
            foreach (string line in text.Split('\n', options: StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                _ = dialog.MessageMemo.Items.Add(line);
            }

            dialog.OKPanel.Visible = true;
            dialog.Window.Visible = true;
        }
        else
        {
            LegacyApplication.ShowMessage(text);
        }
    }

    // A pick that stored a new failure is shown with the file. A drop is a notice. The refusal
    // text is only for a false result that stored a new non-continued failure. A true pick keeps
    // a later CRC failure off this dialog. A false result that left the failure record alone is
    // a joining client, a demo restriction or an e-mail map.
    internal void PresentIfNewFailure(string name, FileLogRecord previousFailure, bool picked)
    {
        FileLogRecord failure = FileBoundary.LastFailure;
        if (ReferenceEquals(failure, objB: previousFailure) || failure is null || failure.Succeeded)
        {
            return;
        }

        if (failure.Report.Validation == "continued")
        {
            PresentFileError(DropNotice(name, failure: failure));
            return;
        }

        if (!picked)
        {
            PresentFileError(FileErrorText(name, previousFailure: previousFailure));
        }
    }

    // A load outside this dialog shows the same file and reason. An unchanged record shows nothing.
    internal void PresentLoadFailure(string name, FileLogRecord previousFailure)
    {
        if (!HasNewFailure(previousFailure))
        {
            return;
        }

        PresentFileError(FileErrorText(name, previousFailure: previousFailure));
    }

    // The same text for a caller that has no dialog in hand. The host message is the fallback
    // PresentFileError uses when the message dialog is absent.
    internal static void PresentRecordedFailure(string name, FileLogRecord? previousFailure)
    {
        if (!HasNewFailure(previousFailure))
        {
            return;
        }

        LegacyApplication.ShowMessage(FileErrorText(name, previousFailure: previousFailure));
    }

    private static bool HasNewFailure(FileLogRecord? previousFailure)
    {
        FileLogRecord failure = FileBoundary.LastFailure;
        return !ReferenceEquals(failure, objB: previousFailure) && failure is not null && !failure.Succeeded;
    }

    internal string[] InlineRows(bool scenario)
    {
        List<Label> rows = scenario ? _scenarioErrorRows : _saveErrorRows;
        if (rows is null)
        {
            return [];
        }

        int count = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].Visible && rows[i].Text.Length > 0)
            {
                count++;
            }
        }

        string[] texts = new string[count];
        int index = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].Visible && rows[i].Text.Length > 0)
            {
                texts[index] = rows[i].Text;
                index++;
            }
        }

        return texts;
    }

    internal string InlineText(bool scenario) => string.Join(separator: " ", values: InlineRows(scenario));

    private static string FileErrorText(string fileName, FileLogRecord? previousFailure)
    {
        FileLogRecord failure = FileBoundary.LastFailure;
        if (!ReferenceEquals(failure, objB: previousFailure) && failure is not null)
        {
            (string text, bool namesTheFile) = ShownRecordText(fileName, record: failure);
            return namesTheFile ? text : $"{RtlHost.Files.HostPath(fileName)}\n{text}";
        }

        return $"{RtlHost.Files.HostPath(fileName)}\nThe open did not read the file.";
    }

    private static string DropNotice(string name, FileLogRecord failure)
    {
        string notice = DroppedObjectReport.DroppedObjectText;
        (string text, bool namesTheFile) = ShownRecordText(name, record: failure);
        return namesTheFile ? $"{notice}\n{text}" : $"{RtlHost.Files.HostPath(name)}\n{notice}\n{text}";
    }

    // The record names the file by its game path. The text the player reads names the host path
    // where the file really is (platform.md section 9). The second item says whether the text names
    // the file at all.
    private static (string, bool NamesTheFile) ShownRecordText(string fileName, FileLogRecord record)
    {
        string text = record.ToString();
        if (fileName.Length == 0)
        {
            return (text, false);
        }

        string expanded;
        try
        {
            expanded = RtlHost.Files.ExpandPath(fileName);
        }
        catch (Exception error) when (error is ArgumentException or UnauthorizedAccessException or NotSupportedException or PathTooLongException)
        {
            expanded = fileName;
        }

        // Pos is one-based, and the upper-case forms keep the lengths of the cp1252 text.
        int position = Pos(AnsiUpperCase(expanded), haystack: AnsiUpperCase(text));
        if (position > 0)
        {
            string shown = RtlHost.Files.HostPath(fileName);
            return ($"{text[..(position - 1)]}{shown}{text[(position - 1 + expanded.Length)..]}", true);
        }

        return (text, Pos(AnsiUpperCase(fileName), haystack: AnsiUpperCase(text)) > 0);
    }

    // The stat cells sit in a 310 by 60 strip. A refusal hides those cells and draws the error
    // as full-width rows in the same strip: the file name fitted with an ellipsis, then the
    // stable code and the location wrapped by words, then the message wrapped by words. A word
    // wider than the strip is fitted with an ellipsis. The last row ends with an ellipsis when
    // more words remain. A good preview puts the cells back. The modal on Open keeps the full text.
    private void ShowPreviewError(string fileName, FileLogRecord previousFailure)
    {
        FileLogRecord failure = FileBoundary.LastFailure;
        string codeLine = "";
        string message = "The open did not read the file.";
        if (!ReferenceEquals(failure, objB: previousFailure) && failure is not null && failure.Report.Error is FormatDiagnostic diagnostic)
        {
            codeLine = LocationLine(diagnostic);
            message = diagnostic.Message;
        }

        ShowInline(ExtractFileName(fileName), codeLine: codeLine, message: message, scenario: Mode == 2);
    }

    private void ShowDroppedPreview(string fileName, DroppedObject dropped)
    {
        string location = dropped.Error is ConversionException conversion
            ? LocationLine(conversion.Diagnostic)
            : dropped.Path is { Length: > 0 } path ? $"{dropped.ClassName} {path}" : dropped.ClassName;
        if (dropped.ClassName.Length > 0 && Pos(dropped.ClassName, haystack: location) == 0)
        {
            location = location.Length == 0 ? dropped.ClassName : $"{dropped.ClassName} {location}";
        }

        string message = dropped.Message.Length > 0 ? dropped.Message : DroppedObjectReport.DroppedObjectText;
        ShowInline(ExtractFileName(fileName), codeLine: location, message: message, scenario: Mode == 2);
    }

    private static string LocationLine(FormatDiagnostic diagnostic)
    {
        string location = diagnostic.Path is { Length: > 0 } path
            ? path
            : diagnostic.Span.IsKnown
                ? string.Create(CultureInfo.InvariantCulture, handler: $"{diagnostic.Span.Line}:{diagnostic.Span.Column}")
                : diagnostic.Offset is long offset
                    ? string.Create(CultureInfo.InvariantCulture, handler: $"0x{offset:x}")
                    : "";
        return location.Length == 0 ? diagnostic.Code : $"{diagnostic.Code} {location}";
    }

    private const int InlineStripWidth = 310;

    private const int InlineStripHeight = 60;

    // The filename edit shares the top of the strip. Rows start under it, in the band the stat
    // cells used, so the name the player is opening stays visible.
    private const int InlineEditBand = 16;

    private void ShowInline(string fileName, string codeLine, string message, bool scenario)
    {
        ShowStatCells(scenario, visible: false);
        Label source = scenario ? ScenarioPlayersLabel : SavedPlayersLabel;
        BaseWindow strip = StripOf(source);
        int width = strip is { WinWidth: > 0 } ? strip.WinWidth : InlineStripWidth;
        int top = EditBand(scenario, strip: strip);
        int height = strip is not null && strip.WinHeight > top ? strip.WinHeight - top : InlineStripHeight - top;
        int limit = Math.Max(1, width - 4);
        ImageLibraryFont font = source?.Font;
        string[] lines = WrapInline(fileName, codeLine: codeLine, message: message, font: font, width: limit, height: height);
        List<Label> rows = EnsureRows(scenario, count: lines.Length, source: source, strip: strip, width: width);
        int rowHeight = RowHeight(font);
        for (int i = 0; i < rows.Count; i++)
        {
            Label row = rows[i];
            bool used = i < lines.Length && lines[i].Length > 0;
            row.Text = used ? lines[i] : "";
            row.Visible = used;
            row.Font = font;
            if (source is not null)
            {
                row.TextColor = source.TextColor;
            }

            row.WinLeft = 2;
            row.WinTop = top + (i * rowHeight);
            row.WinWidth = limit;
        }
    }

    private void RestoreStatStrips()
    {
        ShowStatCells(scenario: false, visible: true);
        ShowStatCells(scenario: true, visible: true);
        HideRows(_saveErrorRows);
        HideRows(_scenarioErrorRows);
    }

    private static void HideRows(List<Label> rows)
    {
        if (rows is null)
        {
            return;
        }

        for (int i = 0; i < rows.Count; i++)
        {
            rows[i].Visible = false;
            rows[i].Text = "";
        }
    }

    private void ShowStatCells(bool scenario, bool visible)
    {
        if (scenario)
        {
            SetStatVisible(ScenarioPlayersLabel, visible: visible);
            SetStatVisible(ScenarioSizeLabel, visible: visible);
            SetStatVisible(ScenarioTownsLabel, visible: visible);
            return;
        }

        SetStatVisible(SavedPlayersLabel, visible: visible);
        SetStatVisible(SavedSizeLabel, visible: visible);
        SetStatVisible(SavedTownsLabel, visible: visible);
        SetStatVisible(SavedTurnsLabel, visible: visible);
    }

    private static void SetStatVisible(Label label, bool visible)
    {
        if (label is null)
        {
            return;
        }

        // Setting Visible again runs the panel setup. A good preview leaves an already
        // visible cell alone, so its frame stays where the layout put it.
        if (label.Visible != visible)
        {
            label.Visible = visible;
        }

        if (label.Window is { } cell && cell.Visible != visible)
        {
            cell.Visible = visible;
        }
    }

    private static BaseWindow StripOf(Label stat)
        => stat?.Window is Panel { Window: { WinWidth: > 0 } strip } ? strip : null;

    private int EditBand(bool scenario, BaseWindow strip)
    {
        Edit edit = scenario ? FileNameEdit : SaveFileNameEdit;
        if (strip is null || edit?.Window != strip)
        {
            return 0;
        }

        int band = edit.WinHeight > 0 ? edit.WinTop + edit.WinHeight : InlineEditBand;
        return band is > 0 and < InlineStripHeight ? band : InlineEditBand;
    }

    private List<Label> EnsureRows(bool scenario, int count, Label source, BaseWindow strip, int width)
    {
        List<Label> rows = scenario ? _scenarioErrorRows : _saveErrorRows;
        rows ??= [];
        if (scenario)
        {
            _scenarioErrorRows = rows;
        }
        else
        {
            _saveErrorRows = rows;
        }

        while (rows.Count < count)
        {
            Label row = new(this)
            {
                Visible = false,
                WinWidth = width,
            };
            if (source?.Font is not null)
            {
                row.Font = source.Font;
            }

            if (strip is not null)
            {
                row.Window = strip;
            }

            rows.Add(row);
        }

        for (int i = 0; i < rows.Count; i++)
        {
            if (strip is not null && rows[i].Window != strip)
            {
                rows[i].Window = strip;
            }
        }

        return rows;
    }

    private static string[] WrapInline(string fileName, string codeLine, string message, ImageLibraryFont font, int width, int height)
    {
        int rowHeight = RowHeight(font);
        int maxRows = Math.Max(1, height / rowHeight);
        List<string> lines = [];
        if (fileName.Length > 0)
        {
            lines.Add(FitWidth(font, width: width, text: fileName, ellipsis: true));
        }

        AppendWrapped(lines, text: codeLine, font: font, width: width, maxRows: maxRows);
        AppendWrapped(lines, text: message, font: font, width: width, maxRows: maxRows);
        return [.. lines];
    }

    private static void AppendWrapped(List<string> lines, string text, ImageLibraryFont font, int width, int maxRows)
    {
        if (text.Length == 0 || lines.Count >= maxRows)
        {
            return;
        }

        string flat = text.Replace("\r", " ").Replace("\n", " ");
        string[] words = flat.Split(separator: ' ', options: StringSplitOptions.RemoveEmptyEntries);
        int index = 0;
        while (lines.Count < maxRows && index < words.Length)
        {
            bool last = lines.Count == maxRows - 1;
            string taken = TakeWords(font, width: width, words: words, index: ref index, ellipsis: last);
            if (taken.Length == 0)
            {
                break;
            }

            lines.Add(taken);
        }
    }

    private static int RowHeight(ImageLibraryFont font)
    {
        if (font is null)
        {
            return 12;
        }

        int height = font.Height > 0 ? font.Height : font.GetTextHeight("Ay");
        return height > 0 ? height : 12;
    }

    private static string TakeWords(ImageLibraryFont font, int width, string[] words, ref int index, bool ellipsis)
    {
        if (index >= words.Length)
        {
            return "";
        }

        if (font is null || width <= 0)
        {
            string rest = string.Join(separator: " ", values: words[index..]);
            index = words.Length;
            return rest;
        }

        string built = "";
        while (index < words.Length)
        {
            string next = built.Length == 0 ? words[index] : $"{built} {words[index]}";
            if (font.GetTextWidth(next) <= width)
            {
                built = next;
                index++;
                continue;
            }

            if (built.Length == 0)
            {
                built = FitWidth(font, width: width, text: words[index], ellipsis: true);
                index++;
            }

            break;
        }

        if (ellipsis && index < words.Length)
        {
            built = FitWidth(font, width: width, text: built.Length == 0 ? "..." : $"{built} ...", ellipsis: true);
        }

        return built;
    }

    private static string FitWidth(ImageLibraryFont font, int width, string text, bool ellipsis)
    {
        if (font is null || width <= 0 || text.Length == 0 || font.GetTextWidth(text) <= width || !ellipsis)
        {
            return text;
        }

        const string mark = "...";
        if (font.GetTextWidth(mark) > width)
        {
            return "";
        }

        int low = 0;
        int high = text.Length;
        while (low < high)
        {
            int mid = (low + high + 1) / 2;
            if (font.GetTextWidth(text[..mid] + mark) <= width)
            {
                low = mid;
            }
            else
            {
                high = mid - 1;
            }
        }

        return text[..low] + mark;
    }

    // AoWFileDialog.pas:188
    public void CloseClick()
    {
        UI.General.PlayButtonSound(0);
        if (_saveEvent is not null)
        {
            if (!_saveEvent.Mode.Contains(SaveGameEventLogModes.DisableCancel))
            {
                Window.Visible = false;
            }
        }
        else
        {
            Window.Visible = false;
        }
    }

    internal static string SaveBaseName(string name, DocumentKind? kind, bool fromFile = false)
    {
        // deviations.md section 116.
        return GateSwitches.EmulateOriginalBugs && Pos(".", haystack: name) != 0
            ? Copy(name, index: 1, count: Pos(".", haystack: name) - 1)
            : fromFile || kind?.HasExtension(ExtractFileExt(name)) == true ? RemoveFinalExtension(name) : name;
    }

    private static bool IsSafeSaveName(string name)
    {
        string[] parts = name.Split(['\\', '/'], options: StringSplitOptions.None);
        return name.Any(char.IsLetterOrDigit)
            && parts.All(part => part.Length > 0 && Trim(part) != "..")
            && !parts[0].Contains(':');
    }

    internal static string RemoveFinalExtension(string name)
    {
        string extension = ExtractFileExt(name);
        return extension.Length == 0 ? name : name[..^extension.Length];
    }

    // The file filter of FindFiles (AoWFileDialog.pas:233). Each family lists its original and its
    // own extension (own-formats.md 2.9), so the shown name tells the two apart.
    public static bool ListsFile(int mode, bool campaign, string extension)
    {
        bool isCampaignSave = DocumentKind.CampaignSave.HasExtension(extension);
        bool isSave = DocumentKind.Save.HasExtension(extension);
        bool includeFile = false;
        includeFile = includeFile || (mode == 1 && campaign && isCampaignSave);
        includeFile = includeFile || (mode == 1 && !campaign && isSave);
        includeFile = includeFile || (mode == 0 && (isSave || isCampaignSave));
        // { Original accepts .asg in every mode, including map selection. }
        includeFile = includeFile || (mode == 2 && DocumentKind.Map.HasExtension(extension)) || isSave;
        return includeFile;
    }

    // AoWFileDialog.pas:233
    public void FindFiles()
    {
        for (int i = 0, last = DateList.Items.Count - 1; i <= last; i++)
        {
            if (DateList.Items.Objects[i] != null)
            {
                (DateList.Items.Objects[i] as IDisposable)?.Dispose();
            }
        }

        Directories.Clear();
        Files.Clear();
        ScenarioPlayersLabel.Text = "";
        ScenarioSizeLabel.Text = "";
        ScenarioTownsLabel.Text = "";
        SavedPlayersLabel.Text = "";
        SavedSizeLabel.Text = "";
        SavedTownsLabel.Text = "";
        SavedTurnsLabel.Text = "";
        RestoreStatStrips();
        string directory = RtlHost.Files.CurrentDirectory;
        if (Copy(directory, index: directory.Length, count: 1) == "\\")
        {
            directory = Copy(directory, index: 1, count: directory.Length - 1);
        }

        foreach (RtlFileEntry entry in RtlHost.Files.FindEntries($"{directory}\\**", attributes: 16))
        {
            if (entry.Name is not "." and not "..")
            {
                if ((entry.Attribute & 0b0001_0000) == 0b0001_0000)
                {
                    _ = Directories.Add(entry.Name);
                }
                else
                {
                    string extension = LowerCase(ExtractFileExt(entry.Name));
                    bool includeFile = ListsFile(Mode, campaign: UI.Engine.Campaign is not null, extension);
                    if (includeFile)
                    {
                        FileTime stamp = new()
                        {
                            Time = FileDateToDateTime(entry.FileDate)
                        };
                        _ = Files.AddObject(entry.Name, item: stamp);
                    }
                }
            }
        }

        FileList.Selected = -1;
        SaveList.Selected = -1;
        DateList.Selected = -1;
        FileList.ListOffset = 0;
        SaveList.ListOffset = 0;
        DateList.ListOffset = 0;
        FileList.Items.Clear();
        SaveList.Items.Clear();
        DateList.Items.Clear();
        Directories.Sort();
        Files.Sort();
        FileList.Items.AddStrings(Directories);
        FileList.Items.AddStrings(Files);
        SaveList.Items.AddStrings(FileList.Items);
        PathEdit.Text = $"{directory}\\";
        for (int i = 0, last = Directories.Count - 1; i <= last; i++)
        {
            _ = DateList.Items.Add("");
        }

        for (int i = 0, last = Files.Count - 1; i <= last; i++)
        {
            string dateTimeToString = DateTimeToStr(Files.Objects[i].Time);
            FileTime? objectValue = Files.Objects[i];
            _ = DateList.Items.AddObject(dateTimeToString, item: objectValue);
        }

        RestoreSortOrder();
    }

    // AoWFileDialog.pas:296
    public void FileDialogWindowCreate()
    {
        Drives = [];
        Directories = [];
        Files = [];
        Directory = $"{UI.Engine.StartupDirectory}Save\\";
        LastFileName = "";
    }

    // AoWFileDialog.pas:305
    public void FileDialogWindowDestroy()
    {
        ReleaseAttempt();
        for (int i = 0, last = DateList.Items.Count - 1; i <= last; i++)
        {
            if (DateList.Items.Objects[i] != null)
            {
                (DateList.Items.Objects[i] as IDisposable)?.Dispose();
            }
        }

        Drives?.Dispose();
        Directories?.Dispose();
        Files?.Dispose();
    }

    // AoWFileDialog.pas:316
    public void OpenbutClick()
    {
        UI.General.PlayButtonSound(0);
        int count = Directories.Count;
        if (FileList.Selected < count && FileList.Selected > -1)
        {
            string directory = RtlHost.Files.CurrentDirectory;
            if (Copy(directory, index: directory.Length, count: 1) == "\\")
            {
                directory = Copy(directory, index: 1, count: directory.Length - 1);
            }

            string item = FileList.Items[FileList.Selected];
            if (RtlHost.Files.SetCurrentDirectory($"{directory}\\{item}"))
            {
                FindFiles();
            }

            FileList.Selected = -1;
        }
        else
        {
            string path = RtlHost.Files.CurrentDirectory;
            if (path.Length > 0 && path[^1] != 92)
            {
                path += "\\";
            }

            switch (Mode)
            {
                case 0:
                    if (IsEmpty(SaveFileNameEdit.Text))
                    {
                        break;
                    }

                    string chosenFileName = path + SaveFileNameEdit.Text;
                    bool campaignName = DocumentKind.CampaignSave.HasExtension(ExtractFileExt(SaveFileNameEdit.Text));
                    if (!RtlHost.Files.FileExists(SaveFileNameEdit.Text))
                    {
                        FileLogRecord previousFailure = FileBoundary.LastFailure;
                        _ = FileBoundary.Open(chosenFileName, profile: campaignName ? GameProfile.Campaign : GameProfile.WorldMap);
                        PresentFileError(FileErrorText(chosenFileName, previousFailure: previousFailure));
                        break;
                    }

                    if (campaignName && UI.Engine.Demo)
                    {
                        ReleaseAttempt();
                        break;
                    }

                    bool prepared = campaignName ? TryPrepareCampaign(chosenFileName) : TryPrepareMap(chosenFileName);
                    if (!prepared)
                    {
                        break;
                    }

                    StrategicMap strategicMap = UI.Engine.StrategicMap;
                    if (strategicMap is not null)
                    {
                        if (strategicMap.CombatMap is not null)
                        {
                            UI.General.ReturnToTitle();
                        }
                        else if (UI.Engine.Campaign is not null)
                        {
                            ExitGameMode campaignMode = SameFile(UI.Engine.Campaign.FileName, second: chosenFileName)
                                ? ExitGameMode.Reload
                                : ExitGameMode.Load;
                            UI.Engine.StrategicMap.ExitGame(campaignMode, done: ExitForLoad);
                        }
                        else
                        {
                            ExitGameMode mapMode = SameFile(UI.Engine.StrategicMap.FileName, second: chosenFileName)
                                ? ExitGameMode.Reload
                                : ExitGameMode.Load;
                            UI.Engine.StrategicMap.ExitGame(mapMode, done: ExitForLoad);
                        }
                    }

                    StrategicMap engineStrategicMap = UI.Engine.StrategicMap;
                    if (engineStrategicMap is null || engineStrategicMap.ExitPending)
                    {
                        Window.Visible = false;
                        LoadSelectedGame(chosenFileName);
                    }

                    LastFileName = chosenFileName;
                    Directory = path;
                    break;
                case 1:
                    if (!IsEmpty(SaveFileNameEdit.Text))
                    {
                        string typed = SaveFileNameEdit.Text;
                        DocumentKind kind = UI.Engine.Campaign is not null ? DocumentKind.CampaignSave : DocumentKind.Save;
                        string edited = SaveBaseName(typed, kind: kind);
                        if (IsEmpty(edited) || !IsSafeSaveName(edited))
                        {
                            PresentFileError("The save name needs a letter or digit and must stay inside the shown folder.");
                            break;
                        }

                        FileLogRecord previousFailure = FileBoundary.LastFailure;
                        try
                        {
                            if (UI.Engine.Campaign is not null)
                            {
                                // The save takes the extension the host writes, beside an original of the same name
                                // (own-formats.md 4.2).
                                SaveFileNameEdit.Text = FileBoundary.WriteName(edited + DocumentKind.CampaignSave.OriginalExtension);
                                SaveCampaign(SaveFileNameEdit.Text);
                            }
                            else if (_saveEvent is not null)
                            {
                                _saveEvent.FileName = FileBoundary.WriteName(edited + DocumentKind.Save.OriginalExtension, directory: path);
                                SaveFileNameEdit.Text = _saveEvent.FileName;
                            }
                            else
                            {
                                SaveFileNameEdit.Text = FileBoundary.WriteName(edited + DocumentKind.Save.OriginalExtension);
                                SaveGame(SaveFileNameEdit.Text);
                            }

                            Window.Visible = false;
                            LastFileName = SaveFileNameEdit.Text;
                            Directory = path;
                        }
                        catch (Exception error) when (error is ArgumentException or UnauthorizedAccessException or NotSupportedException or PathTooLongException)
                        {
                            GameProfile profile = UI.Engine.Campaign is not null ? GameProfile.Campaign : GameProfile.WorldMap;
                            FileBoundary.RecordRefusedWrite(edited, profile: profile, error: error);
                            SaveFileNameEdit.Text = typed;
                            PresentFileError(FileErrorText(edited, previousFailure: previousFailure));
                        }
                        catch (GameFileErrorException)
                        {
                            SaveFileNameEdit.Text = typed;
                            PresentFileError(FileErrorText(edited, previousFailure: previousFailure));
                        }
                    }

                    break;
                case 2:
                    if (!IsEmpty(FileNameEdit.Text) && !RtlHost.Files.FileExists(FileNameEdit.Text))
                    {
                        FileLogRecord previousFailure = FileBoundary.LastFailure;
                        string fullName = path + FileNameEdit.Text;
                        _ = FileBoundary.Open(fullName, profile: GameProfile.WorldMap);
                        PresentFileError(FileErrorText(fullName, previousFailure: previousFailure));
                        break;
                    }

                    if (!IsEmpty(FileNameEdit.Text) && RtlHost.Files.FileExists(FileNameEdit.Text))
                    {
                        PickScenarioMap(UI.ScenarioSetup, name: FileNameEdit.Text);
                        LastFileName = FileNameEdit.Text;
                    }

                    break;
                default:
                    break;
            }
        }
    }

    // AoWFileDialog.pas:394
    public void UpDirBtnClick()
    {
        UI.General.PlayButtonSound(0);
        if (RtlHost.Files.SetCurrentDirectory(".."))
        {
            FindFiles();
        }
    }

    // AoWFileDialog.pas:400
    public void DriveCmbChange()
    {
        string item = DriveComboBox.Items[DriveComboBox.Selected];
        if (RtlHost.Files.SetCurrentDirectory(Copy(DriveComboBox.Items[DriveComboBox.Selected], index: item.Length - 3, count: 3)))
        {
            FindFiles();
        }
        else
        {
            FindDrives();
        }
    }

    // AoWFileDialog.pas:406
    public void FileLBChange(ListBox sender)
    {
        ListBox list = sender;
        FileList.Selected = list.Selected;
        SaveList.Selected = list.Selected;
        DateList.Selected = list.Selected;
        if (Directories.Count - 1 < FileList.Selected)
        {
            string item = FileList.Items[FileList.Selected];
            SaveFileNameEdit.Text = item;
            if (!DocumentKind.CampaignSave.HasExtension(ExtractFileExt(SaveFileNameEdit.Text)))
            {
                FileLogRecord previousFailure = FileBoundary.LastFailure;
                List<DroppedObject> dropped = [];
                StrategicMap map = UI.Engine.CreatePreviewHsm<StrategicMap>(SaveFileNameEdit.Text, profile: GameProfile.WorldMap, dropped: dropped);
                if (map is not null)
                {
                    int count = map.Players.GetCount();
                    SavedPlayersLabel.Text = (count - 1).ToString(CultureInfo.InvariantCulture);
                    switch (map.MapContainer.Width)
                    {
                        case 48:
                            string translatedText = UI.Engine.TranslateResourceString("S");
                            SavedSizeLabel.Text = translatedText;
                            break;
                        case 64:
                            string translateResourceString2 = UI.Engine.TranslateResourceString("M");
                            SavedSizeLabel.Text = translateResourceString2;
                            break;
                        case 96:
                            string translateResourceString3 = UI.Engine.TranslateResourceString("L");
                            SavedSizeLabel.Text = translateResourceString3;
                            break;
                        case 127:
                        case 128:
                            string extraLargeMapLetter = UI.Engine.TranslateResourceString(s_extraLargeMapLetter);
                            SavedSizeLabel.Text = extraLargeMapLetter;
                            break;
                        default:
                            SavedSizeLabel.Text = "?";
                            break;
                    }

                    SavedTownsLabel.Text = map.StructureControl.CityCount.ToString(CultureInfo.InvariantCulture);
                    SavedTurnsLabel.Text = map.Day.ToString(CultureInfo.InvariantCulture);
                    if (dropped.Count > 0)
                    {
                        ShowDroppedPreview(SaveFileNameEdit.Text, dropped: dropped[0]);
                    }
                    else
                    {
                        RestoreStatStrips();
                    }

                    map?.Dispose();
                }
                else
                {
                    ShowPreviewError(SaveFileNameEdit.Text, previousFailure: previousFailure);
                }
            }
            else
            {
                FileLogRecord previousFailure = FileBoundary.LastFailure;
                GameFileTree tree = FileBoundary.Open(SaveFileNameEdit.Text, profile: GameProfile.Campaign);
                if (tree is null)
                {
                    ShowPreviewError(SaveFileNameEdit.Text, previousFailure: previousFailure);
                }
                else
                {
                    SavedPlayersLabel.Text = "";
                    SavedSizeLabel.Text = "";
                    SavedTownsLabel.Text = "";
                    SavedTurnsLabel.Text = "";
                    RestoreStatStrips();
                }
            }
        }
        else
        {
            SavedPlayersLabel.Text = "";
            SavedSizeLabel.Text = "";
            SavedTownsLabel.Text = "";
            SavedTurnsLabel.Text = "";
            RestoreStatStrips();
        }

        FileNameEdit.Text = SaveFileNameEdit.Text;
        ScenarioPlayersLabel.Text = SavedPlayersLabel.Text;
        ScenarioSizeLabel.Text = SavedSizeLabel.Text;
        ScenarioTownsLabel.Text = SavedTownsLabel.Text;
    }

    // AoWFileDialog.pas:586
    public void FileLBDrawItem(in Rect drawRectangle, int drawItem, ref readonly LockedSurface lockedSurface)
    {
        if (Directories.Count > drawItem)
        {
            ImageDraw.Required(UI.Graphics.ListIcons, index: 0).ShowClipped(drawRectangle.Left + 2, drawRectangle.Top + 1, lockedSurface);
        }
    }

    // AoWFileDialog.pas:462
    public void FileDialogShow()
    {
        switch (Mode)
        {
            case 0:
                _ = RtlHost.Files.SetCurrentDirectory(Directory);
                string fileName = ExtractFileName(LastFileName);
                SaveFileNameEdit.Text = fileName;
                FileNameEdit.Text = SaveFileNameEdit.Text;
                string selectAFileToLoad = UI.Engine.TranslateResourceString(s_selectFileToLoadText);
                UI.FileDialogWindow.TitleLabel.Text = selectAFileToLoad;
                UI.FileDialogWindow.SaveFileNameEdit.Editable = false;
                string open = UI.Engine.TranslateResourceString(s_openText);
                UI.FileDialogWindow.OpenButton.Text = open;
                SavePanel.Visible = true;
                NewPanel.Visible = false;
                break;
            case 1:
                _ = RtlHost.Files.SetCurrentDirectory(Directory);
                string fileName2 = ExtractFileName(LastFileName);
                DocumentKind kind = UI.Engine.Campaign is not null ? DocumentKind.CampaignSave : DocumentKind.Save;
                SaveFileNameEdit.Text = SaveBaseName(fileName2, kind: kind, fromFile: true);
                if (!IsEmpty(SaveFileNameEdit.Text))
                {
                    // The default name shows the file the save writes (own-formats.md 4.2).
                    // A stored name the host refuses stays unexpanded.
                    string unexpanded = SaveFileNameEdit.Text + kind.OriginalExtension;
                    try
                    {
                        SaveFileNameEdit.Text = FileBoundary.WriteName(unexpanded);
                    }
                    catch (Exception error) when (error is ArgumentException or UnauthorizedAccessException or NotSupportedException or PathTooLongException)
                    {
                        SaveFileNameEdit.Text = unexpanded;
                    }
                }

                FileNameEdit.Text = SaveFileNameEdit.Text;
                string saveGameAs = UI.Engine.TranslateResourceString(s_saveGameAsText);
                UI.FileDialogWindow.TitleLabel.Text = saveGameAs;
                UI.FileDialogWindow.SaveFileNameEdit.Editable = true;
                string save = UI.Engine.TranslateResourceString(GameText.SaveText);
                UI.FileDialogWindow.OpenButton.Text = save;
                SavePanel.Visible = true;
                NewPanel.Visible = false;
                break;
            case 2:
                string lastExtension = ExtractFileExt(LastFileName);
                if (lastExtension == DocumentKind.Map.OriginalExtension || lastExtension == DocumentKind.Map.OwnExtension)
                {
                    string fileName3 = ExtractFileName(LastFileName);
                    FileNameEdit.Text = fileName3;
                }
                else
                {
                    FileNameEdit.Text = "";
                }

                _ = RtlHost.Files.SetCurrentDirectory($"{UI.Engine.StartupDirectory}Scenario\\Custom\\");
                string selectAMap = UI.Engine.TranslateResourceString(s_selectMapText);
                UI.FileDialogWindow.TitleLabel.Text = selectAMap;
                string select = UI.Engine.TranslateResourceString(s_selectText);
                UI.FileDialogWindow.OpenButton.Text = select;
                SavePanel.Visible = false;
                NewPanel.Visible = true;
                break;
            default:
                break;
        }

        UI.FileDialogWindow.FindDrives();
    }

    // AoWFileDialog.pas:502
    public void MSBarChange(VerticalScrollBar sender)
    {
        VerticalScrollBar bar = sender;
        FileList.ListOffset = bar.Position;
        SaveList.ListOffset = bar.Position;
        DateList.ListOffset = bar.Position;
    }

    // AoWFileDialog.pas:511
    public void SFileNameReturn() => OpenbutClick();

    // AoWFileDialog.pas:516
    public void SFileNameChange()
    {
        FileList.Selected = -1;
        FileLBChange(FileList);
    }

    // AoWFileDialog.pas:522
    public void SaveBtnClick()
    {
        UI.General.PlayButtonSound(0);
        RememberSortByDate(false);
        SortByName();
    }

    internal void SortByName()
    {
        string selected = "";
        if (FileList.Selected != -1)
        {
            selected = FileList.Items[FileList.Selected];
        }

        for (int i = 0, last = Directories.Count - 1; i <= last; i++)
        {
            SaveList.Items.Delete(0);
            DateList.Items.Delete(0);
        }

        if (Mode is 1 or 0)
        {
            SaveList.Items.SortStringsAscending(linkedStrings: [DateList.Items, FileList.Items]);
            FileList.Items.Assign(SaveList.Items);
        }
        else
        {
            if (Mode == 2)
            {
                FileList.Items.SortStringsAscending(linkedStrings: [DateList.Items, SaveList.Items]);
            }
        }

        for (int i = 0, last = Directories.Count - 1; i <= last; i++)
        {
            string directory = Directories[i];
            SaveList.Items.Insert(i, value: directory);
            DateList.Items.Insert(i, value: "");
        }

        if (!IsEmpty(selected))
        {
            int indexOf = FileList.Items.IndexOf(selected);
            FileList.Selected = indexOf;
        }

        FileLBChange(FileList);
    }

    // AoWFileDialog.pas:549
    public void DateBtnClick()
    {
        UI.General.PlayButtonSound(0);
        RememberSortByDate(true);
        SortByDate();
    }

    internal void SortByDate()
    {
        string selected = "";
        if (FileList.Selected != -1)
        {
            selected = FileList.Items[FileList.Selected];
        }

        if (Mode is 1 or 0)
        {
            for (int i = 0, last = SaveList.Items.Count - 1; i <= last; i++)
            {
                FileTime? objectValue = DateList.Items.Objects[i];
                SaveList.Items.Objects[i] = objectValue;
            }

            SaveList.Items.SortStrings(compare: CompareFileDates, linkedStrings: [DateList.Items, FileList.Items]);
        }
        else
        {
            if (Mode == 2)
            {
                for (int i = 0, last = FileList.Items.Count - 1; i <= last; i++)
                {
                    FileTime? objectValue = DateList.Items.Objects[i];
                    FileList.Items.Objects[i] = objectValue;
                }

                FileList.Items.SortStrings(compare: CompareFileDates, linkedStrings: [DateList.Items, SaveList.Items]);
            }
        }

        if (!IsEmpty(selected))
        {
            int indexOf = FileList.Items.IndexOf(selected);
            FileList.Selected = indexOf;
        }

        FileLBChange(FileList);
    }

    // AoWFileDialog.pas:570
    public void SSBarChange() => SaveList.ListOffset = SaveScrollBar.Position;

    // AoWFileDialog.pas:575
    public void FileDialogHide() => FinishDialog();

    // AoWFileDialog.pas:580
    public void FileDialogKeyDown(in int key, ShiftStates shift)
    {
        if (key == 27)
        {
            Window.Visible = false;
        }
    }

    private static string VolumeLabel(string drive)
    {
        if (drive.Length != 3 || drive[1] != ':' || drive[2] != '\\' || drive[0] is 'A' or 'a' or 'B' or 'b')
        {
            return "";
        }

        try
        {
            DriveInfo info = new(drive);
            return info.DriveType == DriveType.Network ? "" : $"{info.VolumeLabel} ";
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _ = error;
            return "";
        }
    }

    public void FindDrives()
    {
        Drives.Clear();
        string drive = $"{RtlHost.Files.VirtualDrive}\\";
        string label = OperatingSystem.IsWindows() ? VolumeLabel(drive) : "";
        _ = Drives.Add($"{label}({drive})");
        DriveComboBox.Items.Clear();
        DriveComboBox.Items.AddStrings(Drives);
        DriveComboBox.Selected = 0;
        FindFiles();
    }

    private static readonly string s_extraLargeMapLetter = "XL";

    private static readonly string s_openText = "Open";

    private static readonly string s_saveGameAsText = "Save game as...";

    private static readonly string s_selectFileToLoadText = "Select a File to Load...";

    private static readonly string s_selectMapText = "Select a Map...";

    private static readonly string s_selectText = "Select";

    internal DelphiStringList? Drives { get; set; }

    internal DelphiStringList? Directories { get; set; }

    internal DelphiStringList<FileTime>? Files { get; set; }

    internal static int CompareFileDates(string s1, string s2, object? o1, object? o2)
    {
        return o1 is null && o2 is null
            ? CompareText(s1, s2)
            : o1 is null
                ? -1
                : o2 is null
                    ? 1
                    : (double)((FileTime)o2).Time > ((FileTime)o1).Time ? 1 : (double)((FileTime)o2).Time < ((FileTime)o1).Time ? -1 : 0;
    }

    private bool AttemptMatches(string name, bool campaign)
    {
        if (_attemptName is null || CompareText(_attemptName, name) != 0 || _attemptIsCampaign != campaign || !_attemptStamped)
        {
            return false;
        }

        DateTime? written;
        try
        {
            written = RtlHost.Files.LastWriteTime(name);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentOutOfRangeException)
        {
            return false;
        }

        if (written is null || written.Value.Ticks != _attemptStampTicks)
        {
            return false;
        }

        try
        {
            using Stream stream = RtlHost.Files.Open(name, mode: FileOpenMode.Read);
            return stream.Length == _attemptLength;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    private void RememberStamp(string name)
    {
        _attemptStamped = false;
        _attemptLength = 0;
        _attemptStampTicks = 0;
        DateTime? written;
        try
        {
            written = RtlHost.Files.LastWriteTime(name);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentOutOfRangeException)
        {
            return;
        }

        if (written is null)
        {
            return;
        }

        try
        {
            using Stream stream = RtlHost.Files.Open(name, mode: FileOpenMode.Read);
            _attemptLength = stream.Length;
            _attemptStampTicks = written.Value.Ticks;
            _attemptStamped = true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentOutOfRangeException)
        {
            _attemptStamped = false;
        }
    }

    private void ReleaseAttempt()
    {
        if (_attemptMap is not null && !ReferenceEquals(_attemptMap, UI.Engine.HexSpriteMap))
        {
            _attemptMap.Dispose();
        }

        if (_attemptStartedMap is not null && !ReferenceEquals(_attemptStartedMap, UI.Engine.HexSpriteMap))
        {
            _attemptStartedMap.Dispose();
        }

        if (_attemptCampaign is not null && !ReferenceEquals(_attemptCampaign, UI.Engine.Campaign))
        {
            _attemptCampaign.Dispose();
        }

        ClearAttempt();
    }

    private void ClearAttempt()
    {
        _attemptMap = null;
        _attemptCampaign = null;
        _attemptStartedMap = null;
        _attemptDrops = null;
        _attemptIsCampaign = false;
        _attemptLength = 0;
        _attemptName = null;
        _attemptStampTicks = 0;
        _attemptStamped = false;
    }

    // The engine can hold a second campaign and a second map. Neither constructor assigns the
    // installed property, so both reads finish before anything closes.
    private bool TryPrepareCampaign(string name)
    {
        ReleaseAttempt();
        FileLogRecord previousFailure = FileBoundary.LastFailure;
        GameFileTree tree = FileBoundary.Open(name, profile: GameProfile.Campaign);
        if (tree is null)
        {
            PresentFileError(FileErrorText(name, previousFailure: previousFailure));
            return false;
        }

        List<DroppedObject> dropped = [];
        if (!UI.Engine.TryReadCampaign(name, tree, dropped: dropped, out WorldMapCampaign? campaign))
        {
            PresentFileError(FileErrorText(name, previousFailure: previousFailure));
            return false;
        }

        GameMap started = null;
        if (campaign.ScenarioStarted)
        {
            bool shown = ShowCampaignProgress(name);
            try
            {
                started = shown
                    ? UI.Engine.ReadDetachedMap(campaign.Stream, dropped: dropped, fileName: name, progress: CampaignMapProgress)
                    : UI.Engine.ReadDetachedMap(campaign.Stream, dropped: dropped, fileName: name);
                if (started is null)
                {
                    campaign.Dispose();
                    PresentFileError(FileErrorText(name, previousFailure: previousFailure));
                    return false;
                }
            }
            finally
            {
                HideCampaignProgress(shown);
            }
        }

        _attemptCampaign = campaign;
        _attemptStartedMap = started;
        _attemptDrops = dropped;
        _attemptIsCampaign = true;
        _attemptName = name;
        RememberStamp(name);
        return true;
    }

    // The progress dialog draws over the running game when a display exists. The map stays
    // installed until the read has returned a map. The song keeps playing until that install.
    private bool ShowCampaignProgress(string name)
    {
        ProgressDialog progress = UI.ProgressDialog;
        if (progress?.Window is null || progress.StatusLabel is null || progress.TitleLabel is null || progress.ProgressBar is null)
        {
            return false;
        }

        string loading = UI.Engine.TranslateResourceString(LayerText.LoadingText);
        string fileName = ExtractFileName(name);
        progress.TitleLabel.Text = $"{loading}: {fileName}...";
        progress.StatusLabel.Text = "";
        progress.ProgressBar.Position = 0;
        progress.ProgressBar.Max = 100;
        progress.Window.Visible = true;
        if (UI.TitleScene?.Window is { Visible: false } && UI.General?.Manager is not null)
        {
            UI.General.Manager.OverlayPriority = 5_000;
        }

        return true;
    }

    private void HideCampaignProgress(bool shown)
    {
        if (!shown)
        {
            return;
        }

        if (UI.General?.Manager is not null)
        {
            UI.General.Manager.OverlayPriority = 0;
        }

        UI.ProgressDialog.Window.Visible = false;
    }

    private void CampaignMapProgress(EngineObject sender, string message, int progression)
    {
        _ = sender;
        UI.General.MapProgress(message, progression);
    }

    private bool TryPrepareMap(string name)
    {
        ReleaseAttempt();
        FileLogRecord previousFailure = FileBoundary.LastFailure;
        List<DroppedObject> dropped = [];
        StrategicMap map = UI.Engine.CreatePreviewHsm<StrategicMap>(name, profile: GameProfile.WorldMap, dropped: dropped);
        if (map is null)
        {
            PresentFileError(FileErrorText(name, previousFailure: previousFailure));
            return false;
        }

        _attemptMap = map;
        _attemptDrops = dropped;
        _attemptIsCampaign = false;
        _attemptName = name;
        RememberStamp(name);
        return true;
    }

    private void InstallPreparedMap(string name)
    {
        StrategicMap map = _attemptMap;
        FileLogRecord previousFailure = FileBoundary.LastFailure;
        ClearAttempt();
        try
        {
            UI.Engine.CloseCampaign();
            UI.Engine.CloseHsm(null);
            if (map.ConnectionType != PlayerConnectionType.Network)
            {
                if (General.LoadGame(UI.General, name))
                {
                    General.StartGame(UI.General);
                }
                else
                {
                    PresentFileError(FileErrorText(name, previousFailure: previousFailure));
                }
            }
            else
            {
                UI.TitleScene.HideScene();
                UI.General.HideWindows();
                UI.TaskBar.TaskWindow.Visible = false;
                string relativePath = RtlHost.Files.ExtractRelativePath(UI.Engine.StartupDirectory, destination: name);
                UI.MultiWindow.Execute(relativePath);
            }
        }
        finally
        {
            if (map is not null && !ReferenceEquals(map, UI.Engine.HexSpriteMap))
            {
                map.Dispose();
            }
        }
    }

    private void InstallPreparedCampaign(string name)
    {
        WorldMapCampaign campaign = _attemptCampaign;
        GameMap started = _attemptStartedMap;
        List<DroppedObject> drops = _attemptDrops ?? [];
        StrategicMap previous = UI.Engine.StrategicMap;
        ClearAttempt();
        if (UI.Engine.StrategicMap is not null)
        {
            UI.Engine.CloseHsm(null);
        }

        UI.Engine.InstallReadCampaign(name, campaign: campaign);
        if (campaign.ScenarioStarted && started is not null)
        {
            _ = AudioHost.SongPlayer.Stop(false);
            AudioHost.SongPlayer.Songs.Clear();
            _ = (AudioHost.SoundSystem?.FadeMusicVolume(0, speed: 1));
            UI.Engine.InstallReadMap(started);
        }
        else if (!campaign.ScenarioStarted)
        {
            started?.Dispose();
            UI.TitleScene.HideScene();
            WorldMap.ShowCampaignMap(UI.WorldMap);
        }

        if (drops.Count > 0)
        {
            DroppedObjectReport report = new(name);
            foreach (DroppedObject dropped in drops)
            {
                report.Dropped.Add(dropped);
            }

            _ = report.Report(UI);
        }

        StrategicMap strategicMap = UI.Engine.StrategicMap;
        if (strategicMap is not null && !ReferenceEquals(strategicMap, objB: previous))
        {
            General.StartGame(UI.General);
        }
    }

    private void SaveGame(string name) => UI.Engine.StrategicMap.SaveGame(name);

    private void SaveCampaign(string name)
        // { Original campaign-save command uses the map save routine. }
        => UI.Engine.StrategicMap.SaveGame(name);

    private static void PickScenarioMap(ScenarioSetup dialog, string name)
    {
        string currentDirectory = RtlHost.Files.CurrentDirectory;
        string relative = RtlHost.Files.ExtractRelativePath(dialog.UI.Engine.StartupDirectory, destination: $"{currentDirectory}\\{name}");
        FileLogRecord previousFailure = FileBoundary.LastFailure;
        bool picked = false;
        try
        {
            picked = dialog.SetupControl.PickMap(relative);
        }
        finally
        {
            dialog.UI.FileDialogWindow.PresentIfNewFailure(relative, previousFailure: previousFailure, picked: picked);
        }
        dialog.UI.FileDialogWindow.Window.Visible = false;
    }

    internal static void OpenSelectedGame(FileDialogWindow dialog) => dialog.LoadSelectedGame(dialog.LastFileName);

    internal static void ShowSaveGameEvent(FileDialogWindow dialog, SaveGameEventLog eventValue, ExecuteDoneEvent done)
    {
        dialog._done = done;
        _ = eventValue.AddRef();
        dialog._saveEvent = eventValue;
        dialog.Mode = 1;
        dialog.Window.Visible = true;
        if (!IsEmpty(eventValue.Directory))
        {
            _ = RtlHost.Files.SetCurrentDirectory(eventValue.Directory);
        }

        dialog.SaveFileNameEdit.Text = eventValue.DefaultName;
        dialog.TitleLabel.Text = eventValue.Title;
        dialog.FindFiles();
    }
}
