using Aow.Engine;
using Aow.Formats.Tree;
using Aow.Game.World.Map;

namespace Aow.Game.Units;

public sealed partial class ArmyId
{

    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        Player = persister.OptionalPlayer(name: "Player", value: Player, width: IdWidth.UnsignedByte, fallback: 0);
        int location = persister.Int32("Location", value: StoredCoordinateImage.From(Location).ToInt32());
        Location = StoredCoordinateImage.FromInt32(location).ReadCheckedLocation("Location", ownDocument: persister.OwnDocument(), refuseOriginal: false);
        UnitIdsDefault = persister.Int32List(name: "UnitIds", list: UnitIds, defaultValue: UnitIdsDefault);
    }
}
