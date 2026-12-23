// Translated from GlobalEnchantmentSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Commands;

using Aow.Game.Draw.Animations;

using Aow.Game.Magic.Abilities;

using Aow.Game.World.Map;

namespace Aow.Game.Magic.Spells;

public class LifeMastery : GlobalEnchantmentSpell
{
    // GlobalEnchantmentSpells.pas:1441
    public LifeMastery(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.LifeMastery)
    {
        SpellType = SpellType.Global;
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.LifeMasteryText);
        BaseManaCost = 1;
        SpellLevel = 4;
        // A default, as in the original. Release/Spells.pfs replaces it with Life when the game pack loads.
        MagicSphere = MagicSphere.Cosmos;
        CastDuration = 40;
        AIBasePriority = 1_000;
    }

    // GlobalEnchantmentSpells.pas:1457
    public override bool ExecuteTokenEvent(SpellTokenEvent eventValue, Troop source, int executeCount)
    {
        _ = base.ExecuteTokenEvent(eventValue, source, executeCount);
        SpellTargets.NotifySpellSphere(source.Player, sphere: MagicSphere.Life, engine: GetEngine());
        MapCoordinate coordinate73 = source.GetLocation();
        int x = coordinate73.X;
        int y = coordinate73.Y;
        int l = coordinate73.MapLevel;
        _ = GetEngine().StrategicMap.ValidateObservation(source.Player, x, y, l, radius: 0);
        TwinkleAnimation twinkle = new(null) { Holder = CreationHolder() };
        // GlobalEnchantmentSpells.pas:1468. AoWEPACK.dpl 0x557F22FC holds 0x08 (Implode).
        twinkle.Setup(GetEngine().GamePack.SpellControl[SpellId.LifeMastery].CastImages.ImageSequences[0], mode: TwinkleModes.Implode, count: 100, radius: 64, duration: 50, startDelay: 30);
        _ = GetEngine().StrategicMap.PlaceHex(twinkle, x, y, l);
        _ = CastSounds.Play(0);
        CastingDone(source, mana: eventValue.EventMana);
        return false;
    }

    // GlobalEnchantmentSpells.pas:1454
    public override GlobalEnchantment CreateEnchantment() => new LifeMasteryEnchantment(null, holder: CreationHolder());
}
