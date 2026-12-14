using System.Globalization;
using Aow.Formats;
using Aow.Game;
using Aow.Game.Saves;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Platform;

/// <summary>
/// One own-format save written after the playable host ignores an input exception. The file
/// lives under the user directory in Postmortem. It is never a player save and never the autosave.
/// </summary>
public static class PostmortemSave
{
    public static string Write(GameEngine engine)
    {
        // NoteIgnored already holds the postmortem write, so this save does not log the later-save warning.
        if (RtlHost.Files is not LayeredFileSystem files)
        {
            throw new IOException("The postmortem save failed. The host has no user directory.");
        }

        GameMap? map = engine.HexSpriteMap;
        bool modified = map is not null && map.Status.Contains(HexSpriteMapStatuses.Modified);
        try
        {
            string folder = Path.Combine(files.UserDirectory, "Postmortem");
            _ = Directory.CreateDirectory(folder);
            bool campaign = engine.Campaign is not null;
            string extension = FileBoundary.WriteExtension(campaign ? DocumentKind.CampaignSave : DocumentKind.Save);
            string path = NextPath(folder, extension);
            if (campaign)
            {
                engine.WriteCampaignPostmortem(path);
            }
            else if (engine.HexSpriteMap is not null)
            {
                GameProfile profile = engine.HexSpriteMap is StrategicMap ? GameProfile.WorldMap : GameProfile.TacticalMap;
                engine.SaveHsm(path, progress: null, profile: profile);
            }
            else
            {
                throw new InvalidOperationException("No game is loaded.");
            }

            return File.Exists(path) ? path : throw new IOException($"The postmortem save failed. {path} was not written.");
        }
        finally
        {
            map?.RestoreModified(modified);
        }
    }

    private static string NextPath(string folder, string extension)
    {
        string stamp = RtlHost.Clock.Now.ToString("yyyyMMdd-HHmmss", provider: CultureInfo.InvariantCulture);
        for (int suffix = 1; suffix <= 100; suffix++)
        {
            string name = suffix == 1 ? $"Postmortem{stamp}{extension}" : $"Postmortem{stamp}-{suffix}{extension}";
            string path = Path.Combine(folder, name);
            if (!File.Exists(path))
            {
                return path;
            }
        }

        throw new IOException("The postmortem save failed. The folder already holds this stamp.");
    }
}
