// Translated from AoWE.pas.
using Aow.Engine.Nodes;

using Aow.Game.Magic.Abilities;

namespace Aow.Game.Audio;

// inherited Songs, SongNames
public sealed class StartupSongList : SongList
{
    // AoWHSMap.PAS:1215
    public StartupSongList(CustomNode? owner) : base(owner) => Songs.OnChange = OriginalSongsChanged;

    // AoWHSMap.PAS:1221
    public void OriginalSongsChanged(object sender)
    {
        SongNames.Clear();
        List<string>? failed = null;
        int tried = Songs.Count;
        for (int i = Songs.Count - 1; i >= 0; i--)
        {
            string name;
            try
            {
                name = AudioPlayback.GetSongName(Songs[i]);
            }
            catch
            {
                failed ??= [];
                failed.Add(Songs[i]);
                name = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.FileNotFoundText);
            }

            SongNames.Insert(0, value: name);
        }

        NoteDroppedSongs(tried, failed: failed);
    }
}
