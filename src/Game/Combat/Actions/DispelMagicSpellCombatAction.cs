#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from UnitSpells.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Magic.Spells;
using Aow.Game.World.Map;

namespace Aow.Game.Combat.Actions;

// spell ID, mana cost charged after execution
public class DispelMagicSpellCombatAction(CustomNode owner) : DispelMagicCombatAction(owner)
{
    // UnitSpells.pas:975
    public new const int ClassId = 131_793;

    public SpellId? SpellId { get; set; } = null;
    public int ManaCost { get; set; }

    // UnitSpells.pas:980
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        SpellId = persister.OptionalId("SpellId", value: SpellId, width: IdWidth.Int32, fallback: 0);
        ManaCost = persister.Int32("ManaCost", value: ManaCost);
    }

    // UnitSpells.pas:987
    protected override void ExecuteCore(Battle combat)
    {
        base.ExecuteCore(combat);
        ExecuteSourceOnlyCore(combat);
    }

    protected override void ExecuteSourceOnlyCore(Battle combat)
    {
        if (ManaCost != 0 && combat.Status.Contains(CombatStatuses.Executing))
        {
            GamePack gamePack = GetEngine().GamePack;
            if (gamePack.SpellControl[Magic.Spells.SpellId.FromInt32(SpellIdExtensions.ToOriginal(SpellId))] is not null)
            {
                CombatUnit source = combat.CombatData.FindId<CombatUnit>(SourceId);
                if (source is { Troop.IsRetired: false })
                {
                    gamePack.SpellControl[Magic.Spells.SpellId.FromInt32(SpellIdExtensions.ToOriginal(SpellId))].CastingDone(source.Troop, mana: ManaCost);
                }
            }
        }
    }
}
