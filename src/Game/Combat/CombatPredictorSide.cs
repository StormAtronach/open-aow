// Translated from AoWE.pas.

namespace Aow.Game.Combat;

// dirty flag. FStrength (ten Integers indexed by TDamageType)
public sealed class CombatPredictorSide : CombatPredictorUnitList
{
    public byte[] UnitsChangedFlags { get; } = new byte[4];
    public int[] Strength { get; } = new int[10];

    // CombatPredictor.pas:278
    public void Reset() => Array.Clear(Strength);

    // CombatPredictor.pas:281
    public int GetStrength(DamageType damageType) => Strength[(int)damageType];

    // CombatPredictor.pas:284
    public int GetStrengthMax(DamageTypes damageTypes)
    {
        int result = 0;
        for (int damageTypeOrdinal = (int)DamageType.Fire; damageTypeOrdinal <= (int)DamageType.NonSpecific; damageTypeOrdinal++)
        {
            DamageType damageType = (DamageType)damageTypeOrdinal;
            if (damageTypes.Contains(damageType.ToFlag()) && result < Strength[(int)damageType])
            {
                result = Strength[(int)damageType];
            }
        }

        return result;
    }
}
