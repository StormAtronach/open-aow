// Translated from GlobalEnchantmentSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Commands;

using Aow.Game.Draw.Animations;

using Aow.Game.Magic.Abilities;

using Aow.Game.World.Map;

namespace Aow.Game.Magic.Spells;

public class PowerLeak : GlobalEnchantmentSpell
{
    // GlobalEnchantmentSpells.pas:1036
    public PowerLeak(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.PowerLeak)
    {
        SpellType = SpellType.Global;
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.PowerLeakText);
        BaseManaCost = 1;
        SpellLevel = 4;
        MagicSphere = MagicSphere.Cosmos;
        CastDuration = 20;
        AIBasePriority = 750;
    }

    // GlobalEnchantmentSpells.pas:1049
    public override bool ExecuteTokenEvent(SpellTokenEvent eventValue, Troop source, int executeCount)
    {
        _ = base.ExecuteTokenEvent(eventValue, source, executeCount);
        MapCoordinate location = source.GetLocation();
        int x = location.X;
        int y = location.Y;
        int mapLevel = location.MapLevel;
        _ = GetEngine().StrategicMap.ValidateObservation(source.Player, x, y, mapLevel, radius: 0);
        TwinkleAnimation animation = new(null) { Holder = CreationHolder() };
        animation.Setup(GetEngine().GamePack.SpellControl[SpellId.PowerLeak].CastImages.ImageSequences[0], mode: TwinkleModes.Implode, count: 100, radius: 64, duration: 50, startDelay: 30);
        _ = GetEngine().StrategicMap.PlaceHex(animation, x, y, L: mapLevel);
        _ = CastSounds.Play(0);
        CastingDone(source, mana: eventValue.EventMana);
        return false;
    }

    // GlobalEnchantmentSpells.pas:1031
    public override GlobalEnchantment CreateEnchantment() => new PowerLeakEnchantment(null, holder: CreationHolder());
}
