// Translated from AoWE.pas.
using Aow.Engine.Nodes;

using Aow.Game.Combat;
using Aow.Game.Draw;

using Aow.Game.Events;

using Aow.Game.Session;

using Aow.Game.World.Map;
using Aow.Game.World.Movement;

using Aow.Rtl;

namespace Aow.Game.Commands;

public class ArmyNegotiateMoveTokenEvent(CustomNode? owner) : MoveArmyTokenEvent(owner)
{
    public new const int ClassId = 135_430;

    // MoveT.PAS:2400
    public override bool Validate()
    {
        // { Matches: Assign inherited Validate to Result before the conjunction. }
        bool result = base.Validate();
        return result && GetEngine().StrategicMap.MapContainer.GetField(Target.X, Target.Y, Target.MapLevel).GetMoveAction(ArmyHexSprite.Army.Player) == MoveAction.Negotiate;
    }

    // MoveT.PAS:2442
    public override bool Animating()
    {
        if (MoveIndex == 1)
        {
            if (ArmyHexSprite.GetMoveStatus() != -1)
            {
                // { Process the negotiate or ordinary move animation. }
                // { Evaluate the map field directly. }
                return GetMapField(Path[0].Location).GetMoveAction(ArmyHexSprite.Army.Player) == MoveAction.Negotiate
                    ? ArmyHexSprite.GetMoveStatus() < 50
                    : ArmyHexSprite.GetMoveStatus() < 100;
            }
            else
            {
                return false;
            }
        }
        else
        {
            return base.Animating();
        }
    }

    // MoveT.PAS:2407
    public override bool CanMoveNext()
    {
        if (MoveIndex == 1)
        {
            // { Evaluate the map field directly. }
            return GetMapField(Path[0].Location).GetMoveAction(ArmyHexSprite.Army.Player) == MoveAction.Negotiate || base.CanMoveNext();
        }
        else
        {
            // { Otherwise retain the successful negotiation test. }
            return base.CanMoveNext();
        }
    }

    // MoveT.PAS:2419
    public override MoveStatus ExecuteMove()
    {
        if (MoveIndex == 1)
        {
            MapField field = GetMapField(Path[0].Location);
            if (field.GetMoveAction(ArmyHexSprite.Army.Player) == MoveAction.Negotiate)
            {
                int direction = GetDirection(1);
                if (direction == 0)
                {
                    direction = GetHexDirection(1);
                }

                if (direction is > 0 and <= 6)
                {
                    ArmyHexSprite.SetDirection(direction.TruncateToByte());
                }
                else
                {
                    ArmyHexSprite.SetDirection(0);
                }

                PathStep stepForX = Path[0];
                PathStep stepForY = Path[0];
                PathStep stepForLevel = Path[0];
                PathStep stepForCost = Path[0];
                NegotiateArmy(ArmyHexSprite.Army.Player, ArmyHexSprite, Selection, stepForX.Location.X, stepForY.Location.Y, L: stepForLevel.Location.MapLevel, movePoints: stepForCost.MoveCost);
                return MoveStatus.Done;
            }
            else
            {
                return base.ExecuteMove();
            }
        }
        else
        {
            return base.ExecuteMove();
        }
    }

    internal static void NegotiateArmy(PlayerId? player, ArmyHexSprite armyHexSprite, int selection, int X, int Y, int L, int movePoints)
    {
        StrategicMap strategicMap = armyHexSprite.GetEngine().StrategicMap;
        if (strategicMap.Players.GetPlayers(player).PlayerType == PlayerType.Human)
        {
            if (player == strategicMap.SeatedPlayer)
            {
                NegotiateRequestEventLog negotiateRequestEventLog = RefCountedInitialization.Run(
                    () => new NegotiateRequestEventLog(null, holder: armyHexSprite),
                    initialize: built =>
                    {
                        built.ArmyId = armyHexSprite.Army.CreateId(selection);
                        built.MovePoints = movePoints;
                        built.Hex = new MapCoordinate(unchecked((sbyte)(byte)X), unchecked((sbyte)(byte)Y), unchecked((sbyte)(byte)L));
                        built.Player = PlayerId.FromOriginal((sbyte)(byte)PlayerIdExtensions.ToOriginal(player));
                    });
                RefCountedInitialization.HandOffAndRelease(negotiateRequestEventLog, handOff: () =>
                {
                    bool isAccepted = strategicMap.MapContainer.GetField(X, Y, L).Fold<INegotiationParty, bool>(
                        false,
                        fold: (isAnyAccepted, party, visit) => party.IncomingNegotiateRequest(negotiateRequestEventLog, visit: visit) || isAnyAccepted);
                    if (isAccepted)
                    {
                        _ = negotiateRequestEventLog.Execute(immediate: true, trigger: ExecuteTrigger.Event, done: null);
                    }
                });
            }
        }
        else if (armyHexSprite.GetEngine().StrategicMap.Players.GetPlayers(player).GetLocal())
        {
            string errorText = "";
            NegotiateRequestEventLog negotiateRequestEventLog = RefCountedInitialization.Run(
                () => new NegotiateRequestEventLog(null, holder: armyHexSprite),
                initialize: built =>
                {
                    built.ArmyId = armyHexSprite.Army.CreateId(selection);
                    built.MovePoints = movePoints;
                    built.Hex = new MapCoordinate(unchecked((sbyte)(byte)X), unchecked((sbyte)(byte)Y), unchecked((sbyte)(byte)L));
                    built.Player = PlayerId.FromOriginal((sbyte)(byte)PlayerIdExtensions.ToOriginal(player));
                });
            RefCountedInitialization.HandOffAndRelease(negotiateRequestEventLog, handOff: () =>
            {
                bool isAccepted = armyHexSprite.GetEngine().StrategicMap.MapContainer.GetField(X, Y, L).Fold<INegotiationParty, bool>(
                    false,
                    fold: (isAnyAccepted, party, visit) => party.IncomingNegotiateRequest(negotiateRequestEventLog, visit: visit) || isAnyAccepted);
                _ = isAccepted && armyHexSprite.GetEngine().StrategicMap.Players.GetPlayers(player).Gems >= negotiateRequestEventLog.Gold
                    ? negotiateRequestEventLog.Accept(ref errorText)
                    : negotiateRequestEventLog.Reject(ref errorText);
            });
        }
    }
}
