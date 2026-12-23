// Translated from SummonSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Magic.Abilities;

namespace Aow.Game.Magic.Spells;

public class SummonAirElemental : SummonSpell
{
    // SummonSpells.pas:366
    public SummonAirElemental(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.SummonAirElemental)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_summonAirElementalText);
        BaseManaCost = 5;
        SpellLevel = 4;
        MagicSphere = MagicSphere.Air;
        UnitIndices.Items.Add(224);
        CastDuration = 40;
        AIBasePriority = 750;
    }

    private static readonly string s_summonAirElementalText = "Summon Air Elemental";
}
