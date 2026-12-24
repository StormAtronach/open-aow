// Translated from GlobalEnchantmentSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Commands;
using Aow.Game.Draw;

using Aow.Game.Magic.Abilities;

using Aow.Game.World.Map;

namespace Aow.Game.Magic.Spells;

public class Harmony : GlobalEnchantmentSpell
{
    // GlobalEnchantmentSpells.pas:969
    public Harmony(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.Harmony)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.HarmonyText);
        SpellType = SpellType.Global;
        BaseManaCost = 15;
        SpellLevel = 4;
        MagicSphere = MagicSphere.Life;
    }

    // GlobalEnchantmentSpells.pas:980
    public override bool ExecuteTokenEvent(SpellTokenEvent eventValue, Troop source, int executeCount)
    {
        _ = base.ExecuteTokenEvent(eventValue, source, executeCount);
        MapCoordinate location = source.GetLocation();
        int x = location.X;
        int y = location.Y;
        int mapLevel = location.MapLevel;
        _ = GetEngine().StrategicMap.ValidateObservation(source.Player, x, y, mapLevel, radius: 0);
        _ = GetEngine().StrategicMap.AddEffect(WorldEffectType.Tranquility);
        _ = CastSounds.Play(0);
        CastingDone(source, mana: eventValue.EventMana);
        return false;
    }

    // GlobalEnchantmentSpells.pas:964
    public override GlobalEnchantment CreateEnchantment() => new HarmonyEnchantment(null, holder: CreationHolder());
}
