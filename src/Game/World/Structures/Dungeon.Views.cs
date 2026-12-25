using Aow.Game.Combat;

namespace Aow.Game.World.Structures;

public partial class Dungeon
{
    // Items that a lost battle left in the dungeon lie on the field of the next one (deviations.md section 171).
    public override string CombatMapName(CombatMapSite site) => SiteCombatMapName(site, prefix: "eDung00", variants: 2);
}
