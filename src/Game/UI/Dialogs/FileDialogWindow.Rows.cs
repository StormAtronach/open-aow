#nullable enable

using Aow.Game.UI.Controls;
using Aow.Rtl;
using static Aow.Rtl.DelphiDateTime;
using static Aow.Rtl.DelphiStrings;
using static Aow.Rtl.DelphiTextCompare;

namespace Aow.Game.UI.Dialogs;

// The name box, the date box and the map list are three views of this one list. A sort
// changes the rows and then copies them, so the three boxes stay the same length.
public sealed partial class FileDialogWindow
{
    private readonly List<FileRow> _rows = [];

    // The synthesized hash takes the identity hash of the record's EqualityContract type, and game
    // code takes no identity hash (issue 417).
    private sealed record FileRow(string Name, bool IsDirectory, FileTime? Stamp)
    {
        public override int GetHashCode()
            => throw new NotSupportedException("FileRow does not support identity hashing on the game thread (issue 417).");
    }

    private void ShowListedFiles()
    {
        if (Directories is not DelphiStringList directories || Files is not DelphiStringList<FileTime> files)
        {
            return;
        }

        _rows.Clear();
        for (int i = 0, last = directories.Count - 1; i <= last; i++)
        {
            _rows.Add(new FileRow(directories[i], IsDirectory: true, Stamp: null));
        }

        for (int i = 0, last = files.Count - 1; i <= last; i++)
        {
            _rows.Add(new FileRow(files[i], IsDirectory: false, Stamp: files.Objects[i]));
        }

        PublishRows();
    }

    private void PublishRows()
    {
        FileList.Items.Clear();
        SaveList.Items.Clear();
        DateList.Items.Clear();
        foreach (FileRow row in _rows)
        {
            _ = FileList.Items.Add(row.Name);
            _ = SaveList.Items.Add(row.Name);
            _ = row.Stamp is null
                ? DateList.Items.Add("")
                : DateList.Items.AddObject(DateTimeToStr(row.Stamp.Time), item: row.Stamp);
        }
    }

    private void SortRowsByName()
    {
        string selected = SelectedRowName();
        List<FileRow> directories = [];
        List<FileRow> files = [];
        foreach (FileRow row in _rows)
        {
            if (row.IsDirectory)
            {
                directories.Add(row);
            }
            else
            {
                files.Add(row);
            }
        }

        files.Sort(CompareRowNames);
        _rows.Clear();
        _rows.AddRange(directories);
        _rows.AddRange(files);
        PublishRows();
        RestoreSelectedName(selected);
        FileLBChange(FileList);
    }

    private void SortRowsByDate()
    {
        string selected = SelectedRowName();
        _rows.Sort(CompareRowsByDate);
        PublishRows();
        RestoreSelectedName(selected);
        FileLBChange(FileList);
    }

    private string SelectedRowName()
    {
        int selected = FileList.Selected;
        return (uint)selected < (uint)_rows.Count ? _rows[selected].Name : "";
    }

    private void RestoreSelectedName(string selected)
    {
        if (IsEmpty(selected))
        {
            return;
        }

        FileList.Selected = FileList.Items.IndexOf(selected);
    }

    private bool RowIsDirectory(int index) => (uint)index < (uint)_rows.Count && _rows[index].IsDirectory;

    private string RowName(int index) => (uint)index < (uint)_rows.Count ? _rows[index].Name : "";

    private static int CompareRowsByDate(FileRow left, FileRow right)
        => CompareFileDates(left.Name, right.Name, left.Stamp, right.Stamp);

    private static int CompareRowNames(FileRow left, FileRow right)
    {
        int result = CompareText(left.Name, right.Name);
        return result == 0 ? left.Name.Length - right.Name.Length : result;
    }
}
