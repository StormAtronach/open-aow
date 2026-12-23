// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.AI.Groups;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using Aow.Rtl;

namespace Aow.Game.Commands;

// unit ID, player
public class DisbandUnitTokenEvent(CustomNode? owner) : TokenEvent(owner)
{
    public new const int ClassId = 135_447;

    public int UnitId { get; set; }
    public PlayerId? Player { get; set; } = PlayerId.Independent;

    // MoveT.PAS:3532
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        Player = persister.OptionalPlayer(name: "Player", value: Player, width: IdWidth.UnsignedByte, fallback: 0);
        UnitId = persister.Int32("UnitId", value: UnitId);
    }

    // MoveT.PAS:3539
    public override ExecuteResult Execute(TokenExecutor tokenEvent)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        Troop? troop = strategicMap.UnitControl.FindUnit(UnitId);
        if (troop is not null && troop.Player == Player)
        {
            using (troop.PinOperation())
            {
                _ = troop.AddRef();
                if (troop.GetRace() == 5 && PlayerIdExtensions.ToOriginal(troop.Player) > 0 && strategicMap.Players.GetPlayers(troop.Player).PlayerRace == 5 && (troop.GetAbilityEnabled(AbilityId.ConcealmentEnchantment) || troop.GetAbilityEnabled(AbilityId.WaterWalking) || troop.GetAbilityEnabled(AbilityId.WindWalking)))
                {
                    strategicMap.Players.GetPlayers(troop.Player).HeroEmerging = true;
                }

                if (!troop.GetAbilityEnabled(AbilityId.Summoned))
                {
                    MapCoordinate coordinate5 = troop.GetLocation();
                    int x = coordinate5.X;
                    int y = coordinate5.Y;
                    int l = coordinate5.MapLevel;
                    PlayerStructure? structure = strategicMap.MapContainer.GetField(x, y, l).FindNoneTransparentHexSprite<PlayerStructure>();
                    ArmyHexSprite? armyHexSprite;
                    if (troop.Owner is not Army || troop.Owner.Count > 1 || (structure is not null && PlayerIdExtensions.ToOriginal(structure.Player) > 0))
                    {
                        MapCoordinate coordinate6 = troop.GetLocation();
                        x = coordinate6.X;
                        y = coordinate6.Y;
                        l = coordinate6.MapLevel;
                        troop.SetOwner(null);
                        armyHexSprite = troop.Place(x, y, l, player: PlayerId.Independent, mode: UnitPlaceModes.ScanArea);
                    }
                    else
                    {
                        // The test above found that an army owns the unit.
                        troop.ArmyOwner!.SetPlayer(PlayerId.Independent);
                        armyHexSprite = troop.ArmyOwner.GetArmyHexSprite();
                    }

                    if (armyHexSprite is not null)
                    {
                        int n = GetEngine().StrategicMap.Random(10);
                        GroupBehavior behavior = n == 0 ? GroupBehavior.GuardArea : n < 7 ? GroupBehavior.Scout : GroupBehavior.Raid;

                        int i = armyHexSprite.Army.Units.IndexOfBehavior(behavior);
                        if (i == -1)
                        {
                            int indexOf = armyHexSprite.Army.Units.IndexOf(troop);
                            armyHexSprite.Army.SetBehavior((1 << indexOf).TruncateToByte(), behavior);
                        }
                        else
                        {
                            Troop unit = armyHexSprite.Army.Units.GetUnit(i);
                            int indexOf = armyHexSprite.Army.Units.IndexOf(troop);
                            // A unit without a group fails in AddUnit as before.
                            armyHexSprite.Army.SetGroup((1 << indexOf).TruncateToByte(), unit.Group!);
                        }
                    }
                    else if (troop.Owner is null)
                    {
                        // The place branch already cleared the owner. An army that still holds the troop stays in play.
                        troop.RetireForLeavePlay();
                    }
                }
                else
                {
                    troop.Killed();
                }

                troop.RemoveEnchantments();
                troop.EndCreationHold();
            }

            StrategicMap engineStrategicMap = GetEngine().StrategicMap;
            if (engineStrategicMap.SeatedPlayer == Player)
            {
                engineStrategicMap.SelectedArmy.Unselect();
            }

            GetEngine().StrategicMap.Players.GetPlayers(Player).UpdateIncome();
        }

        return ExecuteResult.Done;
    }
}
