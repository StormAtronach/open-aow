#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from CombatSpells.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Draw;
using Aow.Game.Magic.Spells;

namespace Aow.Game.Combat.Actions;

// source ID, target ID, casting mana, success, spell ID
public class ExclusiveCombatSpellCombatAction(CustomNode owner) : CombatAction(owner)
{
    public byte SourceId { get; set; }
    public byte TargetId { get; set; }
    public int ManaCost { get; set; }
    public bool Succeeded { get; set; }
    public SpellId? SpellId { get; set; } = null;

    // CombatSpells.pas:502
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        SourceId = persister.Byte("SourceId", value: SourceId);
        TargetId = persister.Byte("TargetId", value: TargetId);
        ManaCost = persister.Int32("ManaCost", value: ManaCost);
        Succeeded = persister.Boolean("Succeeded", value: Succeeded);
        SpellId = persister.OptionalId("SpellId", value: SpellId, width: IdWidth.Int32, fallback: 0);
    }

    // CombatSpells.pas:512
    protected virtual bool AllowsRetiredTarget(CombatObject target) => false;

    protected override ParticipantStatus PrepareParticipants(Battle combat)
    {
        if (IsRetiredCombatObject(combat.CombatData.FindId(SourceId)))
        {
            return ParticipantStatus.Cancel;
        }

        CombatObject? target = combat.CombatData.FindId(TargetId);
        return IsRetiredCombatObject(target) && !AllowsRetiredTarget(target!)
            ? ParticipantStatus.SkipTarget
            : ParticipantStatus.Run;
    }

    protected override void ExecuteCore(Battle combat) => ExecuteSourceOnlyCore(combat);

    protected override void ExecuteSourceOnlyCore(Battle combat)
    {
        if (ManaCost != 0 && combat.Status.Contains(CombatStatuses.Executing))
        {
            CombatObject source = combat.CombatData.FindId(SourceId);
            GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.FromInt32(SpellIdExtensions.ToOriginal(SpellId))].CombatCastingDone(source, mana: ManaCost);
        }
    }

    // CombatSpells.pas:524
    public override bool Play(CombatViewer viewer)
    {
        if (viewer.Time == 0)
        {
            _ = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.FromInt32(SpellIdExtensions.ToOriginal(SpellId))].CastSounds.Play(0);
        }

        if (viewer.Delay == viewer.Time)
        {
            Execute(viewer.Combat);
        }

        return viewer.Delay * 3 > viewer.Time;
    }

    // CombatSpells.pas:532
    public override void ShowObject(CombatViewer viewer, CombatObject combatObject, int frame, int direction, int x, int y, in LockedSurface surface)
    {
        if (combatObject.Id == SourceId)
        {
            _ = combatObject.ShowAttackAnimation(viewer.Time, direction, x, y, surface);
        }
        else
        {
            base.ShowObject(viewer, combatObject, frame, direction, x, y, surface);
        }

        if (combatObject.Id == SourceId)
        {
            Spell spell = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.FromInt32(SpellIdExtensions.ToOriginal(SpellId))];
            GetEngine().CombatFont.SetTextCentered(x + 32, y + 32 + 8, text: spell.SpellName, lockedSurface: surface);
        }
        else
        {
            if (combatObject.Id == TargetId)
            {
                _ = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.FromInt32(SpellIdExtensions.ToOriginal(SpellId))].CastImages.Show(11, x + 32, y + 32, frame: viewer.Time, lockedSurface: surface);
            }
        }
    }

    // CombatSpells.pas:545
    public override void ShowFieldObject(CombatViewer viewer, CombatObject combatObject, int frame, int direction, int x, int y, in LockedSurface surface)
    {
        // { Original calls ShowObject here, bypassing inherited field markers. }
        base.ShowObject(viewer, combatObject, frame, direction, x, y, surface);
        if (combatObject.Id == SourceId)
        {
            Spell spell = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.FromInt32(SpellIdExtensions.ToOriginal(SpellId))];
            GetEngine().CombatFont.SetTextCentered(x + 32, y + 32 + 8, text: spell.SpellName, lockedSurface: surface);
        }
        else
        {
            if (combatObject.Id == TargetId)
            {
                _ = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.FromInt32(SpellIdExtensions.ToOriginal(SpellId))].CastImages.Show(11, x + 32, y + 32, frame: viewer.Time, lockedSurface: surface);
            }
        }
    }
}
