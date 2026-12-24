// Translated from GlobalEnchantmentSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Commands;
using Aow.Game.Draw;

using Aow.Game.Magic.Abilities;

using Aow.Game.World.Map;

namespace Aow.Game.Magic.Spells;

public class WaterMastery : GlobalEnchantmentSpell
{
    // GlobalEnchantmentSpells.pas:806
    public WaterMastery(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.WaterMastery)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.WaterMasteryText);
        SpellType = SpellType.Global;
        BaseManaCost = 1;
        SpellLevel = 4;
        MagicSphere = MagicSphere.Water;
        CastDuration = 40;
        AIBasePriority = 1_000;
    }

    // GlobalEnchantmentSpells.pas:819
    public override bool ExecuteTokenEvent(SpellTokenEvent eventValue, Troop source, int executeCount)
    {
        // { Original ignores the event step. }
        _ = base.ExecuteTokenEvent(eventValue, source, executeCount: 0);
        MapCoordinate location = source.GetLocation();
        int x = location.X;
        int y = location.Y;
        int mapLevel = location.MapLevel;
        SpellTargets.NotifySpellSphere(source.Player, sphere: MagicSphere.Water, engine: GetEngine());
        _ = GetEngine().StrategicMap.ValidateObservation(source.Player, x, y, mapLevel, radius: 0);
        _ = CastSounds.Play(0);
        _ = GetEngine().StrategicMap.AddEffect(WorldEffectType.WaterMastery);
        CastingDone(source, mana: eventValue.EventMana);
        return false;
    }

    // GlobalEnchantmentSpells.pas:801
    public override GlobalEnchantment CreateEnchantment() => new WaterMasteryEnchantment(null, holder: CreationHolder());
}
