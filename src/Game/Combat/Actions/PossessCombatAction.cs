// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Draw;

using Aow.Game.Magic.Abilities;

using Aow.Game.Units;
using Aow.Rtl.Host;

namespace Aow.Game.Combat.Actions;

// (possession succeeded)
public class PossessCombatAction(CustomNode? owner) : SingleTargetCombatAction(owner)
{
    public new const int ClassId = 131_765;

    public bool Successful { get; private set; }

    public override bool TouchSucceeded => Successful;

    // AoWAb.PAS:2471
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        Successful = persister.Boolean("Successful", value: Successful);
    }

    // AoWAb.PAS:2484
    protected override void ExecuteCore(Battle combat)
    {
        if (Successful)
        {
            // The action names two objects of the battle, which keeps its objects until it ends.
            CombatUnit source = combat.CombatData.FindId<CombatUnit>(SourceId)!;
            CombatUnit target = combat.CombatData.FindId<CombatUnit>(TargetId)!;
            for (int i = 0; i <= 2; i++)
            {
                GetEngine().GamePack.AbilityControl.GetAbility<CommandAbility>(AbilityRules.CommandAbilityIds[i]).ResetCommandedUnits(target);
            }

            for (int i = 0; i <= 2; i++)
            {
                GetEngine().GamePack.AbilityControl.GetAbility<CommandAbility>(AbilityRules.CommandAbilityIds[i]).Uncommand(target);
            }

            if (!GateSwitches.EmulateOriginalBugs)
            {
                // A spirit that leaves a body for another one loses the abilities of the old body, and with them the
                // units that the old body took (deviations.md section 233).
                foreach (AbilityId commandAbilityId in AbilityRules.CommandAbilityIds)
                {
                    GetEngine().GamePack.AbilityControl.GetAbility<CommandAbility>(commandAbilityId).ResetCommandedUnits(source);
                }
            }

            Troop? newUnit = target.Troop;
            using Troop.OperationPin newUnitPin = newUnit.PinOperation();
            using Troop.LeavePlaySuspension newUnitStay = newUnit.SuspendLeavePlay();
            _ = newUnit.AddRef();
            target.SetUnit(null);
            target.DestroyObject();
            Troop? oldUnit = source.Troop;
            // The original also takes AddRef on oldUnit here and releases it last (AoWAb.PAS:2504, 2525),
            // which only kept the killed troop alive for the reads below. The operation pin keeps it
            // live instead: source.SetUnit(newUnit) retires the killed troop it then holds last, and
            // the pin exit disposes it once, where the original's last Release did.
            using Troop.OperationPin oldUnitPin = oldUnit.PinOperation();
            oldUnit.Killed();
            oldUnit.SetOwner(null);
            source.SetUnit(newUnit);
            if (oldUnit.UnitStatus.Contains(UnitStatuses.Moving))
            {
                source.Troop.UnitStatus |= UnitStatuses.Moving;
            }

            if (!GateSwitches.EmulateOriginalBugs)
            {
                foreach (AbilityId commandAbilityId in AbilityRules.CommandAbilityIds)
                {
                    GetEngine().GamePack.AbilityControl.GetAbility<CommandAbility>(commandAbilityId).CarryCommand(oldUnit, to: newUnit);
                }
            }

            _ = GetEngine().GamePack.AbilityControl[AbilityId.Possessed].Expand(source.Troop);
            PossessedAbilityData? data;
            int experience;
            if (oldUnit.GetAbilityEnabled(AbilityId.Possessed))
            {
                data = GetEngine().GamePack.AbilityControl.GetAbility<PossessedAbility>(AbilityId.Possessed).GetData(oldUnit);
                experience = data is not null ? data.SourceExperience : 0;
            }
            else
            {
                experience = oldUnit.GetExperience();
            }

            data = GetEngine().GamePack.AbilityControl.GetAbility<PossessedAbility>(AbilityId.Possessed).GetData(source.Troop);
            data?.SourceExperience = source.Troop.UnitLevel + experience;

            _ = newUnit.Release();
        }
    }

    // AoWAb.PAS:2537
    public override bool Play(CombatViewer viewer)
    {
        if (viewer.Time == 0)
        {
            _ = GetEngine().GamePack.AbilityControl[AbilityId.Possess].SfxLibrary.Play(0);
        }

        if (viewer.Delay == viewer.Time)
        {
            Execute(viewer.Combat);
        }

        return viewer.Delay * 2 > viewer.Time;
    }

    // AoWAb.PAS:2529
    public override void ShowObject(CombatViewer viewer, CombatObject combatObject, int frame, int direction, int x, int y, in LockedSurface surface)
    {
        base.ShowObject(viewer, combatObject, frame, direction, x, y, surface);
        if (combatObject.Id == SourceId || combatObject.Id == TargetId)
        {
            _ = GetEngine().GamePack.AbilityControl[AbilityId.Possess].ImageSequences.Show(0, x + 32, y + 32, frame: viewer.Time, lockedSurface: surface);
        }
    }

    // AoWAb.PAS:2477
    public void Initialize(byte sourceId, byte targetId, bool successful)
    {
        SourceId = sourceId;
        TargetId = targetId;
        Successful = successful;
    }
}
