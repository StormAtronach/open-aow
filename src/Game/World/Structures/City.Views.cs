using System.Globalization;
using Aow.Game.Combat;
using Aow.Game.Session;

namespace Aow.Game.World.Structures;

public partial class City
{
    // War mode shows the war panel to every player.
    public override StructureView InfoPanel(PlayerId? viewer)
    {
        StructureView? state = StatePanel();
        return state ?? (ShownToOwner(viewer)
            ? Mode.Contains(Modes.WarMode) ? StructureView.WarCity : StructureView.City
            : Mode.Contains(Modes.WarMode) ? StructureView.WarCity : StructureView.OtherPlayer);
    }

    public override StructureView InfoButton(PlayerId? viewer) => StructureView.CityScreen;

    public override StructureView DoubleClick(PlayerId? viewer) => Player == viewer ? StructureView.CityScreen : StructureView.None;

    // "0", the directions of the neighbors that hold the city, "x" up to four characters, "C000".
    public override string CombatMapName(CombatMapSite site)
    {
        string stem = "0";
        for (int direction = 1; direction <= 6; direction += 1)
        {
            if (site.NeighborHolds(direction, kind: typeof(City)))
            {
                stem += direction.ToString(CultureInfo.InvariantCulture);
                site.FixTag(direction);
            }
        }

        while (stem.Length < 4)
        {
            stem += "x";
        }

        return $"{stem}C000";
    }
}
