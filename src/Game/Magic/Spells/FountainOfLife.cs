// Translated from CitySpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Animations;

using Aow.Game.Magic.Abilities;

using Aow.Game.World.Map;

using Aow.Game.World.Structures;
using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.Magic.Spells;

public class FountainOfLife : CityEnchantmentSpell
{
    // CitySpells.pas:649
    public FountainOfLife(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.FountainOfLife)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.FountainOfLifeText);
        CityTargetMode = CityTargetModes.Own;
        BaseManaCost = 1;
        SpellLevel = 4;
        MagicSphere = MagicSphere.Water;
        EnchantmentId = CityEnchantmentId.FountainOfLife;
        CastDuration = 20;
        AIPriority = 500;
        AICastSituation = CityEnchantmentCastSpellSituations.LeaderInCity;
        AIBudget = 600;
        EnchantmentDispelMana = 50;
    }

    // CitySpells.pas:692
    protected override bool ExecuteTokenEvent(CityTargetSpellTokenEvent tokenEvent, Troop source, int executeCount)
    {
        bool result = base.ExecuteTokenEvent(tokenEvent, source: source, executeCount: executeCount);
        if (executeCount == 0)
        {
            City targetCity = tokenEvent.GetSelectedCity();
            Animation animation = new(null, show: ShowFountain)
            {
                Holder = CreationHolder(),
                AnimationLevel = 27
,
                AnimationMap = GetEngine().StrategicMap,
                Tag = (int)(((uint)(int)targetCity.HexX) | ((uint)(targetCity.HexY << 8)))
            };
            animation.Activate();
        }

        return result;
    }

    // CitySpells.pas:666
    public void ShowFountain(Animation animation, int x, int y, in LockedSurface lockedSurface)
    {
        HexGeometry.HexToPixel(animation.Tag & 0xFF, animation.Tag >>> 8, out int centerX, out int centerY);
        centerX = centerX + 10 - x;
        centerY = centerY - y + 10;
        // { Original resets the process-wide random seed for every draw. }
        PresentationRandom.Seed = 0;
        for (int i = 0; i <= 100; i++)
        {
            int speedX = PresentationRandom.Draw(100) - 50;
            int speedY = PresentationRandom.Draw(5) + 7;
            int offset = Round(speedX * 0.1);
            int time = PresentationRandom.Draw(30);
            if (time < animation.FrameCounter && animation.FrameCounter - time < 90)
            {
                time = (animation.FrameCounter - time) % 30;
                int deltaX = Round((double)(time * speedX) / 30);
                int deltaY = (speedY * time) - Round((double)(time * 0.25) * time);
                if (time > 0)
                {
                    _ = GetEngine().GamePack.SpellControl[SpellId.FountainOfLife].CastImages.Show(0, centerX + deltaX + offset, centerY - deltaY, frame: 0, lockedSurface);
                }
            }
        }

        if (animation.FrameCounter == 120)
        {
            animation.Dispose();
        }
    }
}
