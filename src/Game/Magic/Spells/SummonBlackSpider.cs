// Translated from SummonSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Commands;

using Aow.Game.Magic.Abilities;

namespace Aow.Game.Magic.Spells;

public class SummonBlackSpider : SummonSpell
{
    // SummonSpells.pas:475
    public SummonBlackSpider(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_summonBlackSpiderText);
        SpellId = SpellId.SummonBlackSpider;
        BaseManaCost = 5;
        SpellLevel = 1;
        MagicSphere = MagicSphere.Death;
        UnitIndices.Items.Add(222);
        CastDuration = 5;
        AIBasePriority = 200;
    }

    // SummonSpells.pas:470
    public override void SetupSummonSpellTokenEvent(SummonSpellTokenEvent eventValue) => base.SetupSummonSpellTokenEvent(eventValue);

    private static readonly string s_summonBlackSpiderText = "Summon Black Spider";
}
