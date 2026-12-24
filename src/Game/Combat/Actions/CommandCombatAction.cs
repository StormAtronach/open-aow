// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Draw;

using Aow.Game.Magic.Abilities;

namespace Aow.Game.Combat.Actions;

// (ability ID, success)
public class CommandCombatAction(CustomNode? owner) : SingleTargetCombatAction(owner)
{
    public new const int ClassId = 131_763;

    public AbilityId AbilityId { get; set; }
    public bool Successful { get; private set; }

    public override bool TouchSucceeded => Successful;

    // AoWAb.PAS:5044
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        AbilityId = persister.Id("AbilityId", value: AbilityId, width: IdWidth.Int32, fallback: 0);
        Successful = persister.Boolean("Successful", value: Successful);
    }

    // AoWAb.PAS:5063
    protected override void ExecuteCore(Battle combat)
    {
        if (Successful)
        {
            // The action names two objects of the battle, which keeps its objects until it ends.
            CombatUnit source = combat.CombatData.FindId<CombatUnit>(SourceId)!;
            CombatUnit target = combat.CombatData.FindId<CombatUnit>(TargetId)!;
            source.SetExperience(source.Experience + target.Level);
            for (int i = 0; i <= 2; i++)
            {
                GetEngine().GamePack.AbilityControl.GetAbility<CommandAbility>(AbilityRules.CommandAbilityIds[i]).ResetCommandedUnits(target);
            }

            for (int i = 0; i <= 2; i++)
            {
                GetEngine().GamePack.AbilityControl.GetAbility<CommandAbility>(AbilityRules.CommandAbilityIds[i]).Uncommand(target);
            }

            if (source.Side != target.Side)
            {
                GetEngine().GamePack.AbilityControl.GetAbility<CommandAbility>(AbilityId).Command(source, target);
            }
        }
    }

    // AoWAb.PAS:5081
    public override bool Play(CombatViewer viewer)
    {
        if (viewer.Time == 0)
        {
            _ = GetEngine().GamePack.AbilityControl[AbilityId].SfxLibrary.Play(0);
        }

        if (viewer.Delay == viewer.Time)
        {
            Execute(viewer.Combat);
        }

        return viewer.Delay * 2 > viewer.Time;
    }

    // AoWAb.PAS:5056
    public override void ShowObject(CombatViewer viewer, CombatObject combatObject, int frame, int direction, int x, int y, in LockedSurface surface)
    {
        base.ShowObject(viewer, combatObject, frame, direction, x, y, surface);
        if (combatObject.Id == SourceId)
        {
            _ = GetEngine().GamePack.AbilityControl[AbilityId].ImageSequences.Show(0, x + 32, y + 32, frame: viewer.Time, lockedSurface: surface);
        }
    }

    // AoWAb.PAS:5050
    public void Initialize(byte sourceId, byte targetId, bool successful)
    {
        SourceId = sourceId;
        TargetId = targetId;
        Successful = successful;
    }
}
