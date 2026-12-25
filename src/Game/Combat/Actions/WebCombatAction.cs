// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Rtl.Host;

namespace Aow.Game.Combat.Actions;

// (successful)
public class WebCombatAction(CustomNode? owner) : SingleTargetCombatAction(owner)
{
    public new const int ClassId = 131_768;

    public bool Successful { get; private set; }

    public override bool TouchSucceeded => Successful;

    // AoWAb.PAS:2765
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        Successful = persister.Boolean("Successful", value: Successful);
    }

    // AoWAb.PAS:2778
    protected override void ExecuteCore(Battle combat)
    {
        if (Successful)
        {
            // The action names an object of the battle, which keeps its objects until it ends.
            CombatUnit target = combat.CombatData.FindId<CombatUnit>(TargetId)!;
            _ = GetEngine().GamePack.AbilityControl[AbilityId.Webbed].Expand(target.Troop);
            if (!GateSwitches.EmulateOriginalBugs)
            {
                // As Entangle does it. The original leaves the first attacking player there (deviations.md section 231).
                CombatObject source = combat.CombatData.FindId(SourceId)!;
                DurationAbilityData? data = target.Troop.FindAbilityData<DurationAbilityData>(AbilityId.Webbed);
                data?.PlayerIndex = PlayerId.FromInt32(source.CombatPlayer);
            }
        }
    }

    // AoWAb.PAS:2797
    public override bool Play(CombatViewer viewer)
    {
        if (viewer.Time == 0)
        {
            _ = GetEngine().GamePack.AbilityControl[AbilityId.Web].SfxLibrary.Play(0);
        }

        if (viewer.Delay == viewer.Time)
        {
            Execute(viewer.Combat);
        }

        return viewer.Delay * 2 > viewer.Time;
    }

    // AoWAb.PAS:2789
    public override void ShowObject(CombatViewer viewer, CombatObject combatObject, int frame, int direction, int x, int y, in LockedSurface surface)
    {
        base.ShowObject(viewer, combatObject, frame, direction, x, y, surface);
        if (combatObject.Id == TargetId)
        {
            _ = GetEngine().GamePack.AbilityControl[AbilityId.Web].ImageSequences.Show(0, x + 32, y + 32, frame: viewer.Time, lockedSurface: surface);
        }
    }

    // AoWAb.PAS:2771
    public void Initialize(byte sourceId, byte targetId, bool successful)
    {
        SourceId = sourceId;
        TargetId = targetId;
        Successful = successful;
    }
}
