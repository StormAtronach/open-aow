#nullable disable warnings
// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;

namespace Aow.Game.World.Structures;

// costs, turns left, upkeep, turns total, player, group, unit, unit production
public sealed class ProductionSettings(CustomNode? owner) : EngineObject(owner)
{
    public int Gold { get; set; }
    public int Mana { get; set; }
    public int TurnsLeft { get; set; }
    public int GoldUpkeep { get; set; }
    public int ManaUpkeep { get; set; }
    public int TurnsTotal { get; set; }
    public PlayerId? Player { get; set; } = PlayerId.Independent;
    public int GroupId { get; set; }
    public Unit? Unit { get; set; }
    public int UnitProductionIndex { get; set; }

    // Structur.PAS:114
    public override void Dispose()
    {
        Clear();
        base.Dispose();
    }

    // Structur.PAS:120
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        Gold = persister.Int32("Gold", value: Gold);
        Mana = persister.Int32("Mana", value: Mana);
        TurnsLeft = CountDomain.RequireLoaded(
            persister,
            field: "TurnsLeft",
            value: persister.UnsignedByte("TurnsLeft", value: TurnsLeft),
            minimum: CountDomain.TurnMinimum,
            maximum: CountDomain.TurnMaximum,
            objectName: "ProductionSettings");
        TurnsTotal = CountDomain.RequireLoaded(
            persister,
            field: "TurnsTotal",
            value: persister.UnsignedByte("TurnsTotal", value: TurnsTotal),
            minimum: CountDomain.TurnMinimum,
            maximum: CountDomain.TurnMaximum,
            objectName: "ProductionSettings");
        Player = persister.OptionalPlayer(name: "Player", value: Player, width: IdWidth.UnsignedByte, fallback: 0);
        GroupId = persister.Int32("GroupId", value: GroupId);
        UnitProductionIndex = persister.Int32("UnitProductionIndex", value: UnitProductionIndex);
        Unit = persister.Created("Unit", objectValue: Unit);
        GoldUpkeep = persister.Int32("GoldUpkeep", value: GoldUpkeep);
        ManaUpkeep = persister.Int32("ManaUpkeep", value: ManaUpkeep);
    }

    // Structur.PAS:135 releases the settings hold. The army from Place, and the AI group from
    // GroupProductionProduced, already hold the unit when ProduceUnit.Complete calls Clear.
    // Clear drops this field. A unit with no owner never entered play and ends here.
    public override void Clear()
    {
        TurnsLeft = 0;
        Gold = 0;
        Mana = 0;
        TurnsTotal = 0;
        Player = PlayerId.Independent;
        GroupId = 0;
        UnitProductionIndex = -1;
        Troop? u = Unit;
        Unit = null;
        if (u is not null && u.Owner is null)
        {
            u.RetireForLeavePlay();
        }
    }
}
