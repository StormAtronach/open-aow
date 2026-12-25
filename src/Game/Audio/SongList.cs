// Translated from Sound.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Rtl;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiTextCompare;
using static Aow.Rtl.RtlHost;

namespace Aow.Game.Audio;

// FSongs, FSongNames (the titles, from the files). An engine object with a list of music files
public class SongList : EngineObject
{
    // Sound.pas:801
    public new const int ClassId = 2_162_692;

    private HashSet<string>? _droppedSongs;
    private bool _readingSongs;

    public SongList(CustomNode? owner) : base(owner)
    {
        Songs = new DelphiStringList
        {
            OnChange = SongsChanged
        };
        SongNames = [];
    }

    // Sound.pas:813
    internal void SetSongs(DelphiStringList value) => Songs.Assign(value);

    // Sound.pas:819
    // { Reads the song titles; a file that cannot be read is dropped from the list. }
    internal void SongsChanged(object sender) => ReadSongs(Songs, names: SongNames, reported: ref _droppedSongs, reading: ref _readingSongs);

    // Delete notifies again. A nested call returns and this loop reads every entry.
    internal static void ReadSongs(DelphiStringList songs, DelphiStringList names, ref HashSet<string>? reported, ref bool reading)
    {
        if (reading)
        {
            return;
        }

        reading = true;
        try
        {
            names.Clear();
            for (int i = songs.Count - 1; i >= 0; i--)
            {
                try
                {
                    names.Insert(0, value: AudioPlayback.GetSongName(songs[i]));
                }
                catch
                {
                    NoteDropped(ref reported, name: songs[i]);
                    songs.Delete(i);
                }
            }
        }
        finally
        {
            reading = false;
        }
    }

    // A file that did not open is named once on this list.
    protected void NoteDroppedSong(string name) => NoteDropped(ref _droppedSongs, name: name);

    internal static void NoteDropped(ref HashSet<string>? reported, string name)
    {
        if (!(reported ??= []).Add(name))
        {
            return;
        }

        HostLog.Warning(Logger, text: $"Song list has no song {name}.");
    }

    // Sound.pas:806
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        // The original ReadWrite leaves out the songs under text only (the translate stream).
        if (!persister.Translating())
        {
            persister.Lines(name: "Songs", lines: Songs);
        }
    }

    // Sound.pas:794
    public override void Dispose() => base.Dispose();

    // Sound.pas:832
    public void Search(string path, string ext)
    {
        if (path[^1] != 92)
        {
            path += "\\";
        }

        string fullPath = AudioHost.BaseSoundEnginePath + path;
        Songs.BeginUpdate();
        try
        {
            foreach (RtlFileEntry entry in Files.FindEntries($"{fullPath}*.{ext}", attributes: 0b0011_1111 & ~0b0001_0000))
            {
                _ = Songs.Add(UpperCase(path + entry.Name));
            }
        }
        finally
        {
            Songs.EndUpdate();
        }
    }

    public DelphiStringList Songs { get; }
    public DelphiStringList SongNames { get; }
}
