// Translated from SummonSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Magic.Abilities;

namespace Aow.Game.Magic.Spells;

public class SummonWaterElemental : SummonSpell
{
    // SummonSpells.pas:405
    public SummonWaterElemental(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_summonWaterElementalText);
        SpellId = SpellId.SummonWaterElemental;
        BaseManaCost = 5;
        SpellLevel = 4;
        MagicSphere = MagicSphere.Water;
        UnitIndices.Items.Add(227);
        CastDuration = 40;
        AIBasePriority = 500;
    }

    private static readonly string s_summonWaterElementalText = "Summon Water Elemental";
}
