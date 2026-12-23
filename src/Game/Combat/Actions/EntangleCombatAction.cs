// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Draw;

using Aow.Game.Magic.Abilities;
using Aow.Game.Session;

namespace Aow.Game.Combat.Actions;

// (successful)
public class EntangleCombatAction(CustomNode? owner) : SingleTargetCombatAction(owner)
{
    public new const int ClassId = 131_774;

    public bool Successful { get; private set; }

    public override bool TouchSucceeded => Successful;

    // AoWAb.PAS:2927
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        Successful = persister.Boolean("Successful", value: Successful);
    }

    // AoWAb.PAS:2938
    protected override void ExecuteCore(Battle combat)
    {
        if (Successful)
        {
            // The action names two objects of the battle, which keeps its objects until it ends.
            CombatUnit source = combat.CombatData.FindId<CombatUnit>(SourceId)!;
            CombatUnit target = combat.CombatData.FindId<CombatUnit>(TargetId)!;
            _ = GetEngine().GamePack.AbilityControl[AbilityId.Entangled].Expand(target.Troop);
            UnitEnchantmentAbilityData? data = target.Troop.FindAbilityData<UnitEnchantmentAbilityData>(AbilityId.Entangled);
            data?.EnchantmentPlayerIndex = PlayerId.FromOriginal(source.CombatPlayer);
        }
    }

    // AoWAb.PAS:2960
    public override bool Play(CombatViewer viewer)
    {
        if (viewer.Time == 0)
        {
            _ = GetEngine().GamePack.AbilityControl[AbilityId.Entangle].SfxLibrary.Play(0);
        }

        if (viewer.Delay == viewer.Time)
        {
            Execute(viewer.Combat);
        }

        return viewer.Delay * 2 > viewer.Time;
    }

    // AoWAb.PAS:2953
    public override void ShowObject(CombatViewer viewer, CombatObject combatObject, int frame, int direction, int x, int y, in LockedSurface surface)
    {
        base.ShowObject(viewer, combatObject, frame, direction, x, y, surface);
        if (combatObject.Id == TargetId)
        {
            _ = GetEngine().GamePack.AbilityControl[AbilityId.Entangle].ImageSequences.Show(0, x + 32, y + 32, frame: viewer.Time, lockedSurface: surface);
        }
    }

    // AoWAb.PAS:2932
    public void Initialize(byte sourceId, byte targetId, bool successful)
    {
        SourceId = sourceId;
        TargetId = targetId;
        Successful = successful;
    }
}
