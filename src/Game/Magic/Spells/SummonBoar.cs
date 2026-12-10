// Translated from SummonSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Magic.Abilities;

namespace Aow.Game.Magic.Spells;

public class SummonBoar : SummonSpell
{
    // SummonSpells.pas:354
    public SummonBoar(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_summonBoarText);
        SpellId = SpellId.SummonBoar;
        BaseManaCost = 5;
        SpellLevel = 1;
        MagicSphere = MagicSphere.Earth;
        UnitIndices.Items.Add(235);
        CastDuration = 5;
    }

    private static readonly string s_summonBoarText = "Summon Boar";
}
