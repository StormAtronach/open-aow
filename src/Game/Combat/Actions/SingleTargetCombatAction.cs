#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
namespace Aow.Game.Combat.Actions;

// Mode. SourceId. TargetId
public class SingleTargetCombatAction(CustomNode? owner) : CombatAction(owner)
{
    public SingleTargetModes Mode { get; set; }
    public byte SourceId { get; set; }
    public byte TargetId { get; set; }

    protected override ParticipantStatus PrepareParticipants(Battle combat)
        => IsRetiredCombatObject(combat.CombatData.FindId(SourceId))
            ? ParticipantStatus.Cancel
            : IsRetiredCombatObject(combat.CombatData.FindId(TargetId))
                ? ParticipantStatus.SkipTarget
                : ParticipantStatus.Run;

    // Combat2.pas:732
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        SourceId = persister.Byte("SourceId", value: SourceId);
        TargetId = persister.Byte("TargetId", value: TargetId);
        Mode = persister.Set("Mode", value: Mode);
    }

    // Combat2.pas:749
    public override void ShowFieldObject(CombatViewer viewer, CombatObject combatObject, int frame, int direction, int x, int y, in LockedSurface surface)
    {
        if (!Mode.Contains(SingleTargetModes.Defensive))
        {
            if (combatObject.Id == SourceId)
            {
                ImageDraw.Required(GetEngine().GamePack.CombatImages, index: 2).Show(x + 15, y + 18, lockedSurface: surface);
            }
        }
        else
        {
            if (combatObject.Id == TargetId)
            {
                ImageDraw.Required(GetEngine().GamePack.CombatImages, index: 2).Show(x + 15, y + 18, lockedSurface: surface);
            }
        }

        ShowObject(viewer, combatObject, frame, direction, x, y, surface);
        if (!Mode.Contains(SingleTargetModes.Defensive))
        {
            if (combatObject.Id == TargetId)
            {
                ImageDraw.Required(GetEngine().GamePack.CombatImages, index: 3).Show(x + 15, y + 18, lockedSurface: surface);
            }
        }
        else
        {
            if (combatObject.Id == SourceId)
            {
                ImageDraw.Required(GetEngine().GamePack.CombatImages, index: 3).Show(x + 15, y + 18, lockedSurface: surface);
            }
        }
    }

    // Combat2.pas:764
    public override void ShowFightingObjects(CombatViewer viewer, int frame, int x, int y, in LockedSurface surface)
    {
        CombatObject source = viewer.Combat.CombatData.FindId(SourceId);
        CombatObject target = viewer.Combat.CombatData.FindId(TargetId);
        if (!Mode.Contains(SingleTargetModes.Defensive))
        {
            viewer.DefaultShowFightingObjects(source, target, frame, x, y, surface);
        }
        else
        {
            viewer.DefaultShowFightingObjects(target, target: source, frame, x, y, surface);
        }
    }

    // Combat2.pas:740
    public bool Defensive => Mode.Contains(SingleTargetModes.Defensive);

    // Combat2.pas:743
    public void SetDefensive(bool defensive)
    {
        Mode = defensive
            ? Mode | SingleTargetModes.Defensive
            : Mode & ~SingleTargetModes.Defensive;
    }
}
