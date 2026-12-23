// Translated from AoWE.pas.
using Aow.Engine.Nodes;

using Aow.Formats.Tree;

namespace Aow.Game.Magic.Abilities;

// (enabled)
public class HealingAbilityData(CustomNode? owner) : AbilityData(owner)
{
    public new const int ClassId = 131_758;

    public bool Enabled { get; set; }

    // AoWAb.PAS:3611
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        Enabled = persister.Boolean("Enabled", value: Enabled);
    }

    // AoWAb.PAS:3607
    public override AbilityId? GetAbilityId() => AbilityId.Healing;
}
