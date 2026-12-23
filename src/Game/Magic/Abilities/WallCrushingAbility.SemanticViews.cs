
using Aow.Game.Combat;
using Aow.Game.Combat.Actions;

namespace Aow.Game.Magic.Abilities;

public partial class WallCrushingAbility
{
    // AoWAb.PAS:2081
    public override bool FastBattleExecuteCombatCommand(FastBattleUnit source, FastBattleCommand command)
    {
        // The prefetch that made the command set its target.
        CombatObject target = command.Target!;
        if (target.GetEnabled())
        {
            DamageCombatAction action = CreateDamageCombatAction(source, target, attack: 6, damage: 6, damageTypes: DamageTypes.Wall);
            RefCountedInitialization.HandOffAndRelease(action, handOff: () => source.Combat.ExecuteCombatAction(action));
        }
        return true;
    }
}
