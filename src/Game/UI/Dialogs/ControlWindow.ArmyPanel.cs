using System.Globalization;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.Units;
using Aow.Rtl;

namespace Aow.Game.UI.Dialogs;

public sealed partial class ControlWindow
{
    // Original AoW.exe loads the three-space string. The recovered UpdateArmy source has one space
    // at all eight labels
    public static string UnitMoveText(int points) => $"   {points.ToString(CultureInfo.InvariantCulture)}";

    public void UpdateArmy()
    {
        CheckBox[] checks = [Unit1CheckBox, Unit2CheckBox, Unit3CheckBox, Unit4CheckBox, Unit5CheckBox, Unit6CheckBox, Unit7CheckBox, Unit8CheckBox];
        Frame[] emptyFrames = [EmptySlot1Frame, EmptySlot2Frame, EmptySlot3Frame, EmptySlot4Frame, EmptySlot5Frame, EmptySlot6Frame, EmptySlot7Frame, EmptySlot8Frame];
        Frame[] emptyChecks = [EmptyCheck1Frame, EmptyCheck2Frame, EmptyCheck3Frame, EmptyCheck4Frame, EmptyCheck5Frame, EmptyCheck6Frame, EmptyCheck7Frame, EmptyCheck8Frame];
        Frame[] frames = [Unit1Frame, Unit2Frame, Unit3Frame, Unit4Frame, Unit5Frame, Unit6Frame, Unit7Frame, Unit8Frame];
        Image[] icons = [Unit1MovesIcon, Unit2MovesIcon, Unit3MovesIcon, Unit4MovesIcon, Unit5MovesIcon, Unit6MovesIcon, Unit7MovesIcon, Unit8MovesIcon];
        Gauge[] gauges = [Unit1Gauge, Unit2Gauge, Unit3Gauge, Unit4Gauge, Unit5Gauge, Unit6Gauge, Unit7Gauge, Unit8Gauge];
        for (int i = 0; i < 8; i++)
        {
            checks[i].Checked = false;
            emptyFrames[i].Visible = emptyChecks[i].Visible = true;
            frames[i].ImageLibraryIndexFrame = 12;
        }
        PartyActionLabel1.Visible = PartyActionLabel2.Visible = false;
        // TheMapArmySelected sets the army before this call.
        Army army = UI.General.UnitList!;
        bool readOnly = army.Player != UI.Engine.StrategicMap.SeatedPlayer;
        if (army.Player == PlayerId.Independent)
        {
            PartyMovesPanel.Visible = false;
            PartyInfoPanel.Visible = true;
            PartyInfoLabel.Text = "";
            readOnly = true;
            PartyActionLabel1.Visible = PartyActionLabel2.Visible = true;
            PartyActionLabel1.Text = UI.Engine.TranslateResourceString(s_partyActionText);
            PartyActionLabel2.Text = UI.Engine.TranslateResourceString(((int)army.GetBehavior(255) & 0b0111_1111) switch
            {
                1 => s_patrollingText,
                2 or 3 => s_guardingText,
                4 => s_scoutingText,
                5 => s_seekingRefugeText,
                6 => s_raidingText,
                7 => s_huntingText,
                8 => s_protectingText,
                9 => s_fortifiedText,
                10 => s_berserkText,
                _ => s_wanderingText
            });
        }
        else if (readOnly)
        {
            PartyMovesPanel.Visible = false;
            PartyInfoPanel.Visible = true;
            PartyInfoLabel.Text = AbilityRules.Format(UI.Engine.TranslateResourceString(s_partyOwnerFormat), arguments: [UI.Engine.TranslateResourceString(GameTables.RaceNamesPluralTexts[UI.Engine.StrategicMap.Players.GetPlayers(army.Player).PlayerRace])]);
            PartyControlPanel.Visible = false;
        }
        else
        {
            PartyMovesPanel.Visible = true;
            PartyInfoPanel.Visible = false;
            MoveIcon.Visible = true;
            MoveIcon.CurrentImage = UI.General.MoveTypesToInt32(army.GetPartyMoves(255));
            MovesLabel.Text = army.MovePoints(255).ToString(CultureInfo.InvariantCulture);
            UI.ControlWindow.CheckEnd();
            PartyControlPanel.Visible = true;
            PartyGuardCheckBox.Checked = army.UserMode.Contains(ArmyUserModes.Guard);
        }
        for (int i = 0; i < 8; i++)
        {
            int index = UI.General.SelectedUnits[i];
            if (index == -1)
            {
                continue;
            }

            int selection = (1 << index).TruncateToByte();
            icons[i].CurrentImage = UI.General.MoveTypesToInt32(army.MoveTypes(selection));
            Troop troop = army.Units.GetUnit(index);
            gauges[i].Max = troop.GetHits();
            gauges[i].Position = troop.GetHitPoints();
            checks[i].Text = UnitMoveText(army.MovePoints(selection));
            emptyFrames[i].Visible = false;
            checks[i].Visible = !readOnly;
            emptyChecks[i].Visible = readOnly;
        }
        if (!UI.TaskBar.PartyButton.Visible)
        {
            MainWindow.Visible = true;
        }

        UI.TaskBar.PartyButton.Visible = true;
    }
}
