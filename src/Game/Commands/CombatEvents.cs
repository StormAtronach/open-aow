
using Aow.Game.Combat;

using Aow.Game.Draw;

using Aow.Rtl;

namespace Aow.Game.Commands;

internal static class CombatEvents
{
    internal static void MakeDamageEffectHexSpriteList(int pixelX, int pixelY, DamageTypes damageTypes, bool isResisted, GameEngine engine)
    {
        void MakeEffect(BattleEffectType effectType)
        {
            int count = DelphiRandom.Random(5) + 8;
            for (int effectIndex = 1; effectIndex <= count - 1; effectIndex++)
            {
                BattleEffectSprite effect = engine.CombatMap.AddEffect(effectType);
                // Horizontal speed does not change the arc point count. MakeArcPath stops on height.
                float speed = (float)((PresentationRandom.Draw(10) + 10) * 0.1);
                float gravity = (float)0.5;
                float verticalSpeed = isResisted || effectType == BattleEffectType.DamMagic ? (float)((DelphiRandom.Random(50) + 50) * 0.1) : (float)((DelphiRandom.Random(25) + 25) * 0.1);

                float height = 0;
                Point3DList path = effect.Path;
                EffectPaths.MakeArcPath(pixelX, pixelY, angle: effectIndex * 360 / count, z: ref height, speed, vz: ref verticalSpeed, gravity, list: path);
                effect.Path = path;
            }
        }

        pixelX += 16;
        if (damageTypes.Contains(DamageTypes.Lightning))
        {
            MakeEffect(BattleEffectType.DamLightning);
        }

        if (damageTypes.Contains(DamageTypes.Fire))
        {
            MakeEffect(BattleEffectType.DamFire);
        }

        if (damageTypes.Contains(DamageTypes.Poison))
        {
            MakeEffect(BattleEffectType.DamPoison);
        }

        if (damageTypes.Contains(DamageTypes.Magic))
        {
            MakeEffect(BattleEffectType.DamMagic);
        }

        if (damageTypes.Contains(DamageTypes.Holy))
        {
            MakeEffect(BattleEffectType.DamHoly);
        }

        if (damageTypes.Contains(DamageTypes.Death))
        {
            MakeEffect(BattleEffectType.DamDeath);
        }

        if (damageTypes.Contains(DamageTypes.Cold))
        {
            MakeEffect(BattleEffectType.DamCold);
        }
    }
}
