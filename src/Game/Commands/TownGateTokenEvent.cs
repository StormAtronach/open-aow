// Translated from CitySpells.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Units;
using Aow.Game.World.Map;

namespace Aow.Game.Commands;

// army ID. destination coordinates
public class TownGateTokenEvent(CustomNode? owner) : CityTargetSpellTokenEvent(owner)
{

    // CitySpells.pas:397
    public new const int ClassId = 135_950;

    public ArmyId? ArmyId { get; set; }

    public MapCoordinate TeleportLocation { get; internal set; }

    // CitySpells.pas:391
    public override void Dispose()
    {
        ArmyId?.Dispose();
        base.Dispose();
    }

    // CitySpells.pas:400
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        int location = persister.Int32("TeleportLocation", value: StoredCoordinateImage.From(TeleportLocation).ToInt32());
        TeleportLocation = StoredCoordinateImage.FromInt32(location).ReadCheckedLocation("TeleportLocation", ownDocument: persister.OwnDocument(), refuseOriginal: false);
        ArmyId = persister.Created("ArmyId", objectValue: ArmyId);
    }

    // CitySpells.pas:407
    public override bool Validate(Hero source)
    {
        // The spell gives the event the id, or the load reads it.
        bool result = base.Validate(source) && ArmyId!.Valid();
        if (result)
        {
            int selection = default;
            ArmyHexSprite? armyHexSprite = default;
            _ = ArmyId!.RetrieveArmy(ref armyHexSprite, ref selection);
            // Valid says that the army is there.
            return GetEngine().GamePack.SpellControl.GetSpell<TownGate>(SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))).ValidTeleportLocation(armyHexSprite!, selection, TeleportLocation.X, TeleportLocation.Y, mapLevel: TeleportLocation.MapLevel);
        }

        return result;
    }
}
