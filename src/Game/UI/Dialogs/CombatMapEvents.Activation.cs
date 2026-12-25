using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.UI.Controls;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.UI.Dialogs;

public sealed partial class CombatMapEvents
{
    public void CombatMapActivateMap()
    {
        // The host makes the song player at startup.
        _ = AudioHost.SongPlayer!.Pause(false);
        if (UI.Engine.Demo)
        {
            _ = AudioPlayback.PlaySong("Songs\\Combat\\Defend.IT", fadeOut: 2, fadeIn: 0, loop: true);
        }
        else
        {
            // The song is presentation: it comes from the sound generator (issue 417).
            switch (SoundRandom.Pick(3))
            {
                case 0:
                    _ = AudioPlayback.PlaySong("Songs\\Combat\\Defend.IT", fadeOut: 2, fadeIn: 0, loop: true);
                    break;
                case 1:
                    _ = AudioPlayback.PlaySong("Songs\\Combat\\Outnum.IT", fadeOut: 2, fadeIn: 0, loop: true);
                    break;
                case 2:
                    _ = AudioPlayback.PlaySong("Songs\\Combat\\Races.IT", fadeOut: 2, fadeIn: 0, loop: true);
                    break;
                default:
                    break;
            }
        }

        UI.MapWindow.MapViewer.HexSpriteMap = UI.Engine.CombatMap;
        UI.CombatScanner.Scanner.SetMap(UI.Engine.CombatMap);
        UI.CombatScanner.Scanner.PreviousWidth = 0;
        UI.CombatScanner.Scanner.Incremental = false;
        UI.CombatScanner.Scanner.Sized = false;
        UI.CombatScanner.Scanner.UpdateStep = -1;

        UI.MapWindow.MainWindow.Visible = true;
        StrategicMap strategicMap = UI.Engine.StrategicMap;
        strategicMap.HideWindowsForBattle(UI.General.HideWindows);
        CombatMap.Current = strategicMap.CombatMap;
        UI.Engine.CombatMap = strategicMap.CombatMap;
        UI.MapWindow.MainWindow.Visible = UI.Engine.CombatMap.PlaySounds;
        UI.MapWindow.WorldAlignWidth = UI.MapWindow.MainWindow.Alignment.AlignWidth;
        UI.MapWindow.WorldAlignHeight = UI.MapWindow.MainWindow.Alignment.AlignHeight;
        Rect worldRectangle = UI.MapWindow.WorldRectangle;
        worldRectangle.Left = UI.MapWindow.MainWindow.Alignment.LeftOffset;
        UI.MapWindow.WorldRectangle = worldRectangle;
        Rect worldRectangle2 = UI.MapWindow.WorldRectangle;
        worldRectangle2.Top = UI.MapWindow.MainWindow.Alignment.TopOffset;
        UI.MapWindow.WorldRectangle = worldRectangle2;
        if (UI.MapWindow.WorldAlignWidth == AlignWidth.Both)
        {
            Rect worldRectangle3 = UI.MapWindow.WorldRectangle;
            worldRectangle3.Right = UI.MapWindow.MainWindow.Alignment.RightOffset;
            UI.MapWindow.WorldRectangle = worldRectangle3;
        }
        else
        {
            Rect worldRectangle4 = UI.MapWindow.WorldRectangle;
            worldRectangle4.Right = UI.MapWindow.MainWindow.WinWidth;
            UI.MapWindow.WorldRectangle = worldRectangle4;
        }

        if (UI.MapWindow.WorldAlignHeight == AlignHeight.Both)
        {
            Rect worldRectangle5 = UI.MapWindow.WorldRectangle;
            worldRectangle5.Bottom = UI.MapWindow.MainWindow.Alignment.BottomOffset;
            UI.MapWindow.WorldRectangle = worldRectangle5;
        }
        else
        {
            Rect worldRectangle6 = UI.MapWindow.WorldRectangle;
            worldRectangle6.Bottom = UI.MapWindow.MainWindow.WinHeight;
            UI.MapWindow.WorldRectangle = worldRectangle6;
        }

        UI.MapWindow.MainWindow.Alignment.LeftOffset = UI.MapWindow.MapRectangle.Left;
        UI.MapWindow.MainWindow.Alignment.TopOffset = UI.MapWindow.MapRectangle.Top;
        UI.MapWindow.MainWindow.Alignment.RightOffset = UI.MapWindow.MapRectangle.Right;
        UI.MapWindow.MainWindow.Alignment.BottomOffset = UI.MapWindow.MapRectangle.Bottom;
        UI.MapWindow.MainWindow.WinWidth = UI.MapWindow.MapRectangle.Right;
        UI.MapWindow.MainWindow.WinHeight = UI.MapWindow.MapRectangle.Bottom;
        UI.MapWindow.MainWindow.Alignment.AlignWidth = UI.MapWindow.MapAlignWidth;
        UI.MapWindow.MainWindow.Alignment.AlignHeight = UI.MapWindow.MapAlignHeight;
        UI.MapWindow.MainWindow.Aligned = false;
        UI.TaskBar.WorldPanel.Visible = false;
        UI.TaskBar.CombatPanel.Visible = true;
        UI.TaskBar.UpdateCombatPlayerIndicator();
        UI.TaskBar.AutoCombatCheckBox.Checked = false;
        UI.TaskBar.CombatChatButton.Visible = UI.TaskBar.ChatButton.Visible;
        UI.TaskBar.CombatUnitButton.Visible = false;
        UI.TaskBar.TaskWindow.IsDrawn = false;
        UI.CombatScanner.CombatScannerWindow.Visible = UI.Engine.CombatMap.PlaySounds;
        UI.TaskBar.CombatScannerButton.Visible = UI.Engine.CombatMap.PlaySounds;
        UI.CombatUnitInfo.MainWindow.Visible = false;
        CombatMap combatMap = UI.Engine.CombatMap;
        if (!combatMap.PlaySounds)
        {
            _chatHeight = UI.ChatWindow.MainWindow.WinHeight;
            UI.ChatWindow.MainWindow.Alignment.AlignHeight = AlignHeight.Both;
        }
        else
        {
            _chatHeight = 0;
        }

        if (UI.General.ChatVisible || !combatMap.PlaySounds)
        {
            UI.ChatWindow.MainWindow.Visible = true;
        }
    }
}
