// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;

namespace Aow.Game.Commands;

// UnitId. Mode. ItemId (also spell ID). Parameter
public class HeroUpdateTokenEvent(CustomNode? owner) : TokenEvent(owner)
{
    public new const int ClassId = 135_429;

    public int UnitId { get; set; }
    public HeroUpdateTokenEventMode Mode { get; set; }
    public int ItemId { get; set; }
    public int Parameter { get; set; }

    // Hero.PAS:2279
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        UnitId = persister.Int32("UnitId", value: UnitId);
        Mode = persister.Enum("Mode", value: Mode);
        ItemId = persister.Int32("ItemId", value: ItemId);
        Parameter = persister.Int32("Parameter", value: Parameter);
    }

    // Hero.PAS:2291
    public override ExecuteResult Execute(TokenExecutor? executor)
    {
        bool hasSucceeded = false;
        StrategicMap strategicMap = GetEngine().StrategicMap;
        Troop? troop = strategicMap.UnitControl.FindUnit(UnitId);
        if (troop is null)
        {
            // A missing id is a nil hero. The original reads FPlayer and faults.
            // ExecuteTokenEvent catches the fault, shows the message and returns erDone.
            // Returning erDoneHalt stops the rest of Process.
            _ = troop!.Player;
        }

        if (troop is Hero hero && ((strategicMap.Combat is null && strategicMap.CurrentPlayer == hero.Player) || (strategicMap.Combat is not null && strategicMap.Combat.CombatData.Players.GetPlayers((sbyte)strategicMap.Combat.CombatData.CurrentPlayer).Player == PlayerIdExtensions.ToOriginal(hero.Player))))
        {
            switch (Mode)
            {
                case HeroUpdateTokenEventMode.PlaceItem:
                    hasSucceeded = hero.ExecutePlaceItem(ItemId, position: (HeroItemPosition)Parameter);
                    break;
                case HeroUpdateTokenEventMode.SwapItem:
                    hasSucceeded = hero.ExecuteSwapItem(ItemId, Parameter);
                    break;
                case HeroUpdateTokenEventMode.StartCasting:
                    hasSucceeded = hero.ExecuteStartCasting(SpellId.FromInt32(ItemId));
                    break;
                case HeroUpdateTokenEventMode.CancelCasting:
                    hasSucceeded = hero.ExecuteCancelCasting();
                    break;
                default:
                    break;
            }
        }

        return hasSucceeded ? ExecuteResult.Done : ExecuteResult.DoneHalt;
    }
}

public enum HeroUpdateTokenEventMode : byte
{
    PlaceItem = 0, SwapItem = 1, StartCasting = 2, CancelCasting = 3
}
