// Translated from CitySpells.pas.
using Aow.Engine.Nodes;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Animations;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.World.Structures;
using static Aow.Rtl.DelphiFormat;

namespace Aow.Game.Magic.Spells;

public class Anarchy : CityTargetSpell
{
    // CitySpells.pas:849
    public Anarchy(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.Anarchy)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_anarchyText);
        CityTargetMode = CityTargetModes.Enemy;
    }

    // CitySpells.pas:875
    protected override bool ExecuteTokenEvent(CityTargetSpellTokenEvent tokenEvent, Troop source, int executeCount)
    {
        City targetCity;
        if (executeCount == 0)
        {
            targetCity = tokenEvent.GetSelectedCity();
            // The initialize step below sets it.
            EventLogbook logbook = null!;
            LocationTextEventLog log = RefCountedInitialization.Run(
                () => new LocationTextEventLog(null, holder: CreationHolder()),
                initialize: built =>
                {
                    built.Player = source.Player;
                    built.Text = Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CastFormat), args: [SpellName]);
                    built.SetLocation(level: targetCity.HexLevel, y: targetCity.HexY, x: targetCity.HexX);
                    logbook = GetEngine().StrategicMap.Players.GetPlayers(targetCity.Player).EventLogbook;
                });
            RefCountedInitialization.HandOffAndRelease(log, handOff: () => logbook.AddEvent(log));
            PlayDefaultCityEffects(source, targetCity);
            _ = targetCity.ValidateObservation(source.Player);
            // The city resources of the game all have image sequences.
            if (targetCity.Resource.ImageSequenceList!.GetImageSequence(16) is not null)
            {
                ImageSequenceAnimation animation = new(null, show: ShowAnimation) { Holder = CreationHolder() };
                animation.SetImageSequence(targetCity.Resource.ImageSequenceList.ImageSequences[16]);
                animation.SetPixelXOffset(animation.PixelXOffset - 16);
                animation.SetPixelYOffset(animation.PixelYOffset - 16);
                animation.Looped = true;
                animation.FrameCount = 120;
                int targetCityHexLevel = targetCity.HexLevel;
                int targetCityHexY = targetCity.HexY;
                int hexX = targetCity.HexX;
                _ = GetEngine().StrategicMap.PlaceHex(animation, hexX, targetCityHexY, L: targetCityHexLevel);
            }

            return true;
        }
        else
        {
            if (executeCount == 50)
            {
                targetCity = tokenEvent.GetSelectedCity();
                targetCity.ExecuteAnarchy();
                CastingDone(source, mana: tokenEvent.EventMana);
                return false;
            }
            else
            {
                return true;
            }
        }
    }

    // CitySpells.pas:858
    public override bool ValidTargetCity(Troop source, City targetCity)
    {
        bool result = base.ValidTargetCity(source, targetCity);
        // A city without an owner has nobody to rebel against and no logbook (docs/specs/deviations.md section 211).
        return result && targetCity.Player is not null && targetCity.Player != PlayerId.Independent && !targetCity.Enchantments.Contains(CityEnchantmentIds.AntiMagicShell);
    }

    // CitySpells.pas:867
    public void ShowAnimation(Animation animation, int x, int y, in LockedSurface lockedSurface)
    {
        // The spell builds an image sequence. Another animation fails. Null stays null.
        ImageSequenceAnimation imageSequenceAnimation = (ImageSequenceAnimation)animation;
        // The spell sets the sequence before it places the animation.
        if (imageSequenceAnimation.ImageSequence!.GetUnloopedFrameIndex(imageSequenceAnimation.FrameCounter) == 0 && GetEngine().AnimationDetail != 0)
        {
            // The sample is presentation: it comes from the sound generator (issue 417).
            int random = SoundRandom.Pick(2);
            _ = AudioPlayback.PlaySample(AbilityRules.ExplosionSfx[random]);
        }
    }

    private static readonly string s_anarchyText = "Anarchy";
}
