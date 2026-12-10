// Translated from SummonSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Magic.Abilities;

namespace Aow.Game.Magic.Spells;

public class SummonMermaid : SummonSpell
{
    // SummonSpells.pas:488
    public SummonMermaid(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_summonMermaidText);
        SpellId = SpellId.SummonMermaid;
        BaseManaCost = 5;
        SpellLevel = 1;
        MagicSphere = MagicSphere.Death;
        UnitIndices.Items.Add(218);
        CastDuration = 5;
        AIBasePriority = -1;
    }

    private static readonly string s_summonMermaidText = "Summon Mermaid";
}
