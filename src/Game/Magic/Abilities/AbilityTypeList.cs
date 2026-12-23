// Translated from AoWE.pas.
using Aow.Rtl;

namespace Aow.Game.Magic.Abilities;

public sealed class AbilityTypeList : DelphiList<Ability>
{
    // Ability.PAS:2033
    // AbilityControl adds registered abilities only, so a slot below Count is never empty.
    public Ability GetAbility(int index) => List[index]!;
}
