#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from AoWE.pas.
using Aow.Engine;

using Aow.Engine.Nodes;

using Aow.Formats.Tree;

using Aow.Game.Magic.Spells;

namespace Aow.Game.Combat.Actions;

// (spell ID, source/target IDs, spell data, mana)
public class UnitSpellCombatAction(CustomNode? owner) : CombatAction(owner)
{
    public new const int ClassId = 131_779;

    public SpellId? SpellId { get; set; } = null;
    public byte SourceId { get; set; }
    public byte TargetId { get; set; }

    public int[] SpellData { get; } = new int[2];

    public int Mana { get; set; }

    // Spells.PAS:1102
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        SpellId = persister.OptionalId("SpellId", SpellId, width: IdWidth.Int32, fallback: 0);
        SourceId = persister.Byte("SourceId", SourceId);
        TargetId = persister.Byte("TargetId", TargetId);
        persister.Int32Array(name: "SpellData", values: SpellData);
        Mana = persister.Int32("Mana", Mana);
    }

    // Spells.PAS:1111
    protected override ParticipantStatus PrepareParticipants(Battle combat)
        => IsRetiredCombatObject(combat.CombatData.FindId(SourceId))
            ? ParticipantStatus.Cancel
            : IsRetiredCombatObject(combat.CombatData.FindId(TargetId))
                ? ParticipantStatus.SkipTarget
                : ParticipantStatus.Run;

    protected override void ExecuteCore(Battle combat)
        => GetEngine().GamePack.SpellControl.GetSpell<UnitSpell>(Magic.Spells.SpellId.FromInt32(SpellIdExtensions.ToOriginal(SpellId))).ExecuteCombatAction(combat, action: this);

    protected override void ExecuteSourceOnlyCore(Battle combat)
        => GetEngine().GamePack.SpellControl.GetSpell<UnitSpell>(Magic.Spells.SpellId.FromInt32(SpellIdExtensions.ToOriginal(SpellId))).ExecuteCombatCastingDone(combat, action: this);

    // Spells.PAS:1115
    public override bool Play(CombatViewer viewer)
    {
        Execute(viewer.Combat);
        return false;
    }
}
