// Translated from SummonSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Magic.Abilities;

namespace Aow.Game.Magic.Spells;

public class SummonGoldDragon : SummonSpell
{
    // SummonSpells.pas:418
    public SummonGoldDragon(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_summonGoldDragonText);
        SpellId = SpellId.SummonGoldDragon;
        BaseManaCost = 5;
        SpellLevel = 4;
        MagicSphere = MagicSphere.Life;
        UnitIndices.Items.Add(216);
        CastDuration = 40;
        AIBasePriority = 750;
    }

    private static readonly string s_summonGoldDragonText = "Summon Gold Dragon";
}
