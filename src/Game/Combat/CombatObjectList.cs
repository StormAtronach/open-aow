// Translated from AoWE.pas.
using Aow.Rtl;

namespace Aow.Game.Combat;

// inherited list, count
public sealed class CombatObjectList : DelphiList<CombatObject>
{
    // AIGroup.pas:7352
    // The battle adds only its objects, so every slot below the count holds one.
    public CombatObject GetObject(int index) => List[index]!;
}
