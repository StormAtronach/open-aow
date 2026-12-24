
using Aow.Game.Net;
using Aow.Game.Session;

namespace Aow.Game.Combat;

public sealed partial class TacticalBattle
{
    // AoWTC.pas:5134. The native remote methods access only the common PCS list.
    public static void RestorePlayerConnection(PlayerCommunicationControl control, int playerNumber)
    {
        PlayerCommunicationSettings settings = control.PlayerCommunicationSettingsList.Players[playerNumber];
        settings.ConnectionMode = ConnectionMode.Global;
        settings.SystemId = 0;
    }

    public override void Finalize()
    {
        // A battle that reaches no engine has no world map and no battle map, so it takes the
        // original's no-map branches (issue 335, G5 guard rule).
        // A throw from the map release still runs the base finalize, which clears the executing
        // flag. The first exception leaves the method.
        GameEngine? engine = FindEngine();
        World.Map.StrategicMap? strategicMap = engine?.StrategicMapOrNull;
        CombatMap? combatMap = null;
        TeardownSequence teardown = new();
        teardown.Step("restore connections", step: () =>
        {
            if (strategicMap is null)
            {
                return;
            }

            for (int i = 0; i < CombatData.Players.GetCount(); i++)
            {
                int playerNumber = CombatData.Players.GetPlayers((sbyte)i).Player;
                if (strategicMap.Players.GetPlayers((sbyte)playerNumber).PlayerType != PlayerType.Human)
                {
                    RestorePlayerConnection(strategicMap.PlayerCommunicator.PlayerCommunicationControl, playerNumber);
                }
            }
        });
        teardown.Step("read combat map", step: () => combatMap = engine?.CombatMap);
        teardown.Step("clear selection", step: () => combatMap?.UnitSelection.Clear());
        teardown.Step("battle ending", step: () => combatMap?.OnBattleEnding(this));
        teardown.Step("release combat map", step: () =>
        {
            if (combatMap is not null)
            {
                // The engine that has the combat map also has the strategic map.
                engine!.StrategicMap.ReleaseCombatMap();
            }
        });
        teardown.Step("finalize battle", step: FinalizeBattle);
        teardown.Finish();

        void FinalizeBattle() => base.Finalize();
    }
}
