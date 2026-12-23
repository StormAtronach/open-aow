using Aow.Game.Combat;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;

namespace Aow.Headless;

// The input of the headless host. A directed cast stays accepted and no dialog opens.
// A combat spell uses the ranged token. Any other handed caster is released.
public sealed class HeadlessPlayerInput : IPlayerInput
{
    public void ChooseSpellTargets(SpellCaster caster) => _ = caster.Release();

    public void ChooseCombatSpellTarget(CombatSpellCaster caster)
        => new SpellSweepPlayerInput().ChooseCombatSpellTarget(caster);
}
