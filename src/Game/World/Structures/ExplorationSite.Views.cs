using System.Globalization;
using Aow.Game.Combat;
using Aow.Game.Session;
using static Aow.Rtl.DelphiRandom;

namespace Aow.Game.World.Structures;

public partial class ExplorationSite
{
    public override StructureView InfoPanel(PlayerId? viewer) => StatePanel() ?? StructureView.ExplorationSite;

    public override StructureView InfoButton(PlayerId? viewer)
    {
        _ = Search();
        return StructureView.None;
    }

    // A site fight takes one of Variants maps, lays out the items of the site and fixes every
    // neighbor tag. Another fight at the site takes the blank map.
    protected static string SiteCombatMapName(CombatMapSite site, string prefix, int variants)
    {
        if (!site.SiteCombat)
        {
            return "Blank000";
        }

        site.TakesCombatItems = true;
        string stem = prefix + Random(variants).ToString(CultureInfo.InvariantCulture);
        for (int direction = 1; direction <= 6; direction += 1)
        {
            site.FixTag(direction);
        }

        return stem;
    }
}
