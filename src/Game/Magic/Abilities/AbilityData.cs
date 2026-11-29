#nullable disable warnings
// Translated from AoWE.pas.
using Aow.Engine.Nodes;

using Aow.Formats.Tree;

namespace Aow.Game.Magic.Abilities;

// { Interface declaration run owned by P1. }
// (Next,)
public class AbilityData(CustomNode? owner) : EngineObject(owner)
{
    public AbilityData? Next { get; set; }

    // Ability.PAS:1234
    public override void PersistFields(IPersister persister) => base.PersistFields(persister);

    // Ability.PAS:1230
    public virtual AbilityId? GetAbilityId() => null;
}
