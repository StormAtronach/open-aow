// Translated from CombatTE.pas.
using Aow.Engine.Collections;
using Aow.Engine.Nodes;

using Aow.Game.Combat;

using Aow.Game.Net;

using static Aow.Rtl.DelphiRandom;

namespace Aow.Game.Commands;

// { ot=1 }
public class TacticalBattleEndTurnTokenEvent(CustomNode? owner) : TokenEvent(owner)
{

    // CombatTE.pas:175
    public new const int ClassId = 2_236_420;

    // CombatTE.pas:178
    public override ExecuteResult Execute(TokenExecutor executor)
    {
        _ = base.Execute(executor);
        RandSeed = GetEngine().StrategicMap.Random(16777215);
        CombatMap combatMap = GetEngine().CombatMap;
        int turnIndex = combatMap.Combat.CombatData.TurnOrder.IndexOf((byte)combatMap.CurrentCombatPlayer);
        bool found = false;
        while (!found)
        {
            turnIndex++;
            CombatMap engineCombatMap = GetEngine().CombatMap;
            if (engineCombatMap.Combat.CombatData.TurnOrder.Count <= turnIndex)
            {
                turnIndex = 0;
                engineCombatMap.Combat.NewRound();
            }

            CombatMap getCountCombatMap = GetEngine().CombatMap;
            for (int i = 0, last = getCountCombatMap.Combat.CombatData.GetCount() - 1; i <= last; i++)
            {
                bool isOnTurn = getCountCombatMap.Combat.CombatData.GetObjects(i) is not null and CombatUnit;
                if (isOnTurn)
                {
                    CombatObject combatObject = getCountCombatMap.Combat.CombatData.GetObjects(i);
                    // An empty combat turn order wraps to index 0 and reads the stored default, as TByteList.Get does.
                    int combatPlayerIndex = getCountCombatMap.Combat.CombatData.TurnOrder.ItemOrDefault(turnIndex, defaultValue: getCountCombatMap.Combat.CombatData.TurnOrderDefault);
                    isOnTurn = combatObject.CombatPlayer == combatPlayerIndex;
                }

                if (isOnTurn && getCountCombatMap.Combat.CombatData.GetObjects(i).GetEnabled())
                {
                    found = true;
                }
            }
        }

        CombatMap newTurnCombatMap = GetEngine().CombatMap;
        // The same empty turn order reads the stored default again for NewTurn, as TByteList.Get does.
        int nextCombatPlayerIndex = newTurnCombatMap.Combat.CombatData.TurnOrder.ItemOrDefault(turnIndex, defaultValue: newTurnCombatMap.Combat.CombatData.TurnOrderDefault);
        newTurnCombatMap.NewTurn((sbyte)nextCombatPlayerIndex);
        return ExecuteResult.Done;
    }
}
