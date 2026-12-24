// Translated from CombatSpells.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Draw;
using Aow.Game.Magic.Spells;

namespace Aow.Game.Combat.Actions;

// source ID, target byte list, casting mana, success, spell ID
public class MultiTargetCombatSpellCombatAction(CustomNode? owner) : CombatAction(owner)
{

    public byte SourceId { get; protected set; }

    public List<byte> TargetIds { get; } = [];

    /// <summary>The stored default of <see cref="TargetIds"/>, 0 from the constructor.</summary>
    public byte TargetIdsDefault { get; private set; }

    public int ManaCost { get; set; }

    private bool _succeeded;

    public SpellId? SpellId { get; protected set; } = null;

    // CombatSpells.pas:563
    public override void Dispose() => base.Dispose();

    // CombatSpells.pas:569
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        SourceId = persister.Narrow<byte>("SourceId", persister.Byte("SourceId", value: SourceId));
        TargetIdsDefault = persister.ByteList(name: "TargetIds", list: TargetIds, defaultValue: TargetIdsDefault);
        ManaCost = persister.Int32("ManaCost", value: ManaCost);
        _succeeded = persister.Boolean("Succeeded", value: _succeeded);
        SpellId = persister.OptionalId("SpellId", value: SpellId, width: IdWidth.Int32, fallback: 0);
    }

    // CombatSpells.pas:579
    protected override ParticipantStatus PrepareParticipants(Battle combat)
    {
        if (IsRetiredCombatObject(combat.CombatData.FindId(SourceId)))
        {
            return ParticipantStatus.Cancel;
        }

        for (int i = TargetIds.Count - 1; i >= 0; i--)
        {
            if (IsRetiredCombatObject(combat.CombatData.FindId(TargetIds[i])))
            {
                TargetIds.RemoveAt(i);
            }
        }

        return ParticipantStatus.Run;
    }

    protected override void ExecuteCore(Battle combat)
    {
        if (ManaCost != 0 && combat.Status.Contains(CombatStatuses.Executing))
        {
            CombatObject? source = combat.CombatData.FindId(SourceId);
            GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.FromInt32(SpellIdExtensions.ToOriginal(SpellId))].CombatCastingDone(source, mana: ManaCost);
        }
    }

    // CombatSpells.pas:591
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

        return viewer.Delay * 5 > viewer.Time;
    }

    // CombatSpells.pas:599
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
            Spell? spell = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.FromInt32(SpellIdExtensions.ToOriginal(SpellId))];
            GetEngine().CombatFont.SetTextCentered(x + 32, y + 32 + 8, text: spell.SpellName, lockedSurface: surface);
        }
        else
        {
            if (TargetIds.IndexOf(combatObject.Id) != -1)
            {
                _ = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.FromInt32(SpellIdExtensions.ToOriginal(SpellId))].CastImages.Show(11, x + 32, y + 32, frame: viewer.Time, lockedSurface: surface);
            }
        }
    }

    // CombatSpells.pas:612
    public override void ShowFieldObject(CombatViewer viewer, CombatObject combatObject, int frame, int direction, int x, int y, in LockedSurface surface)
    {
        // { Original calls ShowObject here, bypassing inherited field markers. }
        base.ShowObject(viewer, combatObject, frame, direction, x, y, surface);
        if (combatObject.Id == SourceId)
        {
            Spell? spell = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.FromInt32(SpellIdExtensions.ToOriginal(SpellId))];
            GetEngine().CombatFont.SetTextCentered(x + 32, y + 32 + 8, text: spell.SpellName, lockedSurface: surface);
        }
        else
        {
            if (TargetIds.IndexOf(combatObject.Id) != -1)
            {
                _ = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.FromInt32(SpellIdExtensions.ToOriginal(SpellId))].CastImages.Show(11, x + 32, y + 32, frame: viewer.Time, lockedSurface: surface);
            }
        }
    }

    // CombatSpells.pas:624
    public override void ShowFightingObjects(CombatViewer viewer, int frame, int x, int y, in LockedSurface surface)
    {
        CombatObject? source = viewer.Combat.CombatData.FindId(SourceId);
        viewer.DefaultShowFightingObjects(null, target: source, frame, x, y, surface);
    }
}
