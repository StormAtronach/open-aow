#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Rtl;

namespace Aow.Game.Combat.Actions;

public class SelfDestructCombatAction(CustomNode? owner) : DamageCombatAction(owner)
{
    public new const int ClassId = 131_764;

    // AoWAb.PAS:2116
    protected override void ExecuteCore(Battle combat)
    {
        CombatObject source = combat.CombatData.FindId(SourceId);
        CombatObject target = combat.CombatData.FindId(TargetId);
        DamageDone = source.DoDamage(target, Damage).TruncateToByte();
        if (Effects != DamageTypes.None)
        {
            _ = target.ExecuteDamageEffects(Effects);
        }

        ExecuteSourceOnlyCore(combat);
    }

    protected override void ExecuteSourceOnlyCore(Battle combat)
    {
        CombatObject source = combat.CombatData.FindId(SourceId);
        _ = source.ExecuteDamage(source.HitPoints);
    }

    // AoWAb.PAS:2127
    public override void ShowObject(CombatViewer viewer, CombatObject combatObject, int frame, int direction, int x, int y, in LockedSurface surface)
    {
        base.ShowObject(viewer, combatObject, frame, direction, x, y, surface);
        if ((combatObject.Id == TargetId || combatObject.Id == SourceId) && viewer.Time >= viewer.Delay - 2)
        {
            _ = GetEngine().GamePack.AbilityControl[AbilityId.SelfDestruct].ImageSequences.Show(40, x + 32, y + 32, frame: viewer.Time, lockedSurface: surface);
        }
    }
}
