// Translated from GlobalEnchantmentSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Animations;

using Aow.Game.Magic.Abilities;

using Aow.Game.World.Map;

namespace Aow.Game.Magic.Spells;

public class DeathMastery : GlobalEnchantmentSpell
{
    // GlobalEnchantmentSpells.pas:1577
    public DeathMastery(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.DeathMastery)
    {
        SpellType = SpellType.Global;
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.DeathMasteryText);
        BaseManaCost = 1;
        SpellLevel = 4;
        // A default, as in the original. Release/Spells.pfs replaces it with Death when the game pack loads.
        MagicSphere = MagicSphere.Cosmos;
        CastDuration = 40;
        AIBasePriority = 1_000;
    }

    // GlobalEnchantmentSpells.pas:1618
    public override bool ExecuteTokenEvent(SpellTokenEvent eventValue, Troop source, int executeCount)
    {
        _ = base.ExecuteTokenEvent(eventValue, source, executeCount);
        SpellTargets.NotifySpellSphere(source.Player, sphere: MagicSphere.Death, engine: GetEngine());
        MapCoordinate coordinate63 = source.GetLocation();
        int x = coordinate63.X;
        int y = coordinate63.Y;
        int l = coordinate63.MapLevel;
        _ = GetEngine().StrategicMap.ValidateObservation(source.Player, x, y, l, radius: 0);
        StrategicMap strategicMap = GetEngine().StrategicMap;
        Animation animation = new(null, show: ShowAnimation)
        {
            Holder = CreationHolder(),
            AnimationLevel = 28
,
            AnimationMap = strategicMap,
            Tag = (strategicMap.ViewWidth & 0xFFFF) | (strategicMap.ViewHeight << 16)
        };
        animation.Activate();

        _ = CastSounds.Play(0);
        CastingDone(source, mana: eventValue.EventMana);
        return false;
    }

    // GlobalEnchantmentSpells.pas:1590
    public override GlobalEnchantment CreateEnchantment() => new DeathMasteryEnchantment(null, holder: CreationHolder());

    // GlobalEnchantmentSpells.pas:1593
    public void ShowAnimation(Animation animation, int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        PresentationRandom.Seed = GetEngine().StrategicMap.Frame - animation.FrameCounter;
        int count = GetEngine().AnimationDetail switch
        {
            0 => 5,
            2 => 20,
            _ => 10,
        };
        for (int i = 0; i <= count - 1; i++)
        {
            int x = PresentationRandom.Draw(animation.Tag & 0xFFFF);
            int y = PresentationRandom.Draw((int)(uint)animation.Tag >>> 16);
            int speed = PresentationRandom.Draw(15) + 5;
            int image = PresentationRandom.Draw(3);
            // { Preserve the original image/displacement register lifetimes. }
            int d = (animation.FrameCounter - 45) * speed;
            x -= d * 2;
            y += d;
            _ = CastImages.Show(image, lockedSurface.ClipRectangle.Left + x, lockedSurface.ClipRectangle.Top + y, frame: 0, lockedSurface);
        }

        if (animation.FrameCounter == 90)
        {
            animation.Dispose();
        }
    }
}
