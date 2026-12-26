// Translated from CombatSpells.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Units;

namespace Aow.Game.Combat.Actions;

// source ID, target ID, casting mana, success
public class TacticalBattleTerrorCombatAction(CustomNode? owner) : CombatAction(owner)
{
    // CombatSpells.pas:1707
    public new const int ClassId = 131_785;
    private byte _sourceId;
    private byte _targetId;

    public int ManaCost { get; set; }

    // CombatTE.pas reads this flag through a hard cast to the exclusive action.
    public bool Succeeded { get; private set; }

    // CombatSpells.pas:1713
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        _sourceId = persister.Narrow<byte>("SourceId", persister.Byte("SourceId", value: _sourceId));
        _targetId = persister.Narrow<byte>("TargetId", persister.Byte("TargetId", value: _targetId));
        ManaCost = persister.Int32("ManaCost", value: ManaCost);
        Succeeded = persister.Boolean("Succeeded", value: Succeeded);
    }

    // CombatSpells.pas:1723
    protected override ParticipantStatus PrepareParticipants(Battle combat)
        => IsRetiredCombatObject(combat.CombatData.FindId(_sourceId))
            ? ParticipantStatus.Cancel
            : IsRetiredCombatObject(combat.CombatData.FindId(_targetId))
                ? ParticipantStatus.SkipTarget
                : ParticipantStatus.Run;

    protected override void ExecuteCore(Battle combat)
    {
        if (Succeeded)
        {
            // The action names an object of the battle, which keeps its objects until it ends.
            CombatUnit target = combat.CombatData.FindId<CombatUnit>(_targetId)!;
            _ = GetEngine().GamePack.AbilityControl[AbilityId.Panicked].Expand(target.Troop);
        }

        ExecuteSourceOnlyCore(combat);
    }

    protected override void ExecuteSourceOnlyCore(Battle combat)
    {
        if (ManaCost != 0 && combat.Status.Contains(CombatStatuses.Executing))
        {
            // The action names an object of the battle, which keeps its objects until it ends.
            CombatUnit source = combat.CombatData.FindId<CombatUnit>(_sourceId)!;
            GetEngine().GamePack.SpellControl[SpellId.Terror].CastingDone(source.Troop, mana: ManaCost);
        }
    }

    // CombatSpells.pas:1740
    public override bool Play(CombatViewer viewer)
    {
        Execute(viewer.Combat);
        return false;
    }

    // CombatSpells.pas:1747
    public void Generate(CombatObject source, CombatObject target)
    {
        Succeeded = false;
        _sourceId = source.Id;
        _targetId = target.Id;
        if (!target.GetAbilityEnabled(AbilityId.Panicked) && !target.GetAbilityEnabled(AbilityId.Fearless) && target is CombatUnit targetUnit && !target.GetImmunityTypes().Contains(DamageTypes.Death) && targetUnit.Troop.GetUnitType() != UnitType.Machine)
        {
            Succeeded = HitChance.HitRole(6 - target.GetResistance(), engine: GetEngine());
        }
    }
}
