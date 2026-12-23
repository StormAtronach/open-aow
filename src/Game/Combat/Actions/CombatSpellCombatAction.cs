#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from CombatSpells.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Draw;
using Aow.Game.Magic.Spells;

namespace Aow.Game.Combat.Actions;

// spell ID, casting mana. source and target IDs inherited
public class CombatSpellCombatAction(CustomNode? owner) : DamageCombatAction(owner)
{
    // CombatSpells.pas:447
    public new const int ClassId = 131_778;

    public SpellId? SpellId { get; set; } = null;
    public int ManaCost { get; set; }

    // CombatSpells.pas:452
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        SpellId = persister.OptionalId("SpellId", value: SpellId, width: IdWidth.Int32, fallback: 0);
        ManaCost = persister.Int32("ManaCost", value: ManaCost);
    }

    // CombatSpells.pas:459
    protected override void ExecuteCore(Battle combat)
    {
        base.ExecuteCore(combat);
        ExecuteSourceOnlyCore(combat);
    }

    protected override void ExecuteSourceOnlyCore(Battle combat)
    {
        if (ManaCost != 0 && combat.Status.Contains(CombatStatuses.Executing))
        {
            CombatObject source = combat.CombatData.FindId(SourceId);
            GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.FromInt32(SpellIdExtensions.ToOriginal(SpellId))].CombatCastingDone(source, mana: ManaCost);
        }
    }

    // CombatSpells.pas:471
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

        return viewer.Delay * 2 > viewer.Time;
    }

    // CombatSpells.pas:479
    public override void ShowObject(CombatViewer viewer, CombatObject combatObject, int frame, int direction, int x, int y, in LockedSurface surface)
    {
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

    // CombatSpells.pas:490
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
