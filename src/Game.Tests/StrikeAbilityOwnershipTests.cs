using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Second-engine pack ownership (issue 335, decision of 2026-11-24). Removing strike from an owner
// walks the ability control of the owner's engine. The strike ability itself and the legacy global
// both belong to another engine, whose pack has no strike enhancement.
[Collection("Engine")]
[EngineState]
public sealed class StrikeAbilityOwnershipTests
{
    [Fact]
    public void RemovalWalksThePackOfTheOwnersEngine()
    {
        GameEngine engine = EngineFixture.Engine;
        AbilityControl control = engine.GamePack.AbilityControl;
        int enhancementId = -1;
        foreach (CatalogSlot<Ability?> slot in CatalogSequence.Forward(control.Abilities))
        {
            if (slot.Entry is StrikeEnhancementAbility)
            {
                enhancementId = slot.Slot;
                break;
            }
        }
        Assert.True(enhancementId >= 0);
        AbilityOwner owner = new(null) { Holder = engine };
        owner.SetAbilityCount(control.Abilities.Count);
        owner.SetAbilitySet(AbilityId.Strike, value: 1);
        owner.SetAbilitySet(AbilityId.FromInt32(enhancementId), value: 1);

        GameEngine otherEngine = new(null);
        GamePack otherPack = GamePack.Create(null, holder: otherEngine);
        otherEngine.GamePack = otherPack;
        StrikeAbility otherStrike = new(null, holder: otherEngine);
        otherPack.AbilityControl.RegisterAbility(otherStrike);
        Assert.Same(otherEngine, otherPack.GetEngine());
        Assert.Same(otherEngine, otherStrike.GetEngine());
        // The strike was built while the global held the fixture's pack. Its image sequences still
        // take the image library manager of its own engine's pack.
        Assert.Same(otherPack.ImageLibraryManager, otherStrike.ImageSequences.ImageLibraryManager);
        Assert.NotSame(engine.GamePack.ImageLibraryManager, otherStrike.ImageSequences.ImageLibraryManager);
        GamePack? previousPack = GamePack.Current;
        GamePack.Current = otherPack;
        try
        {
            Assert.True(otherStrike.Remove(owner));
        }
        finally
        {
            GamePack.Current = previousPack;
        }

        Assert.False(owner.GetAbilitySetAt(AbilityId.Strike));
        Assert.False(owner.GetAbilitySetAt(AbilityId.FromInt32(enhancementId)));
        Assert.Equal(AbilityId.Strike.Value + 1, otherPack.AbilityControl.Abilities.Count);
        List<Ability?> live = [];
        foreach (CatalogSlot<Ability?> slot in CatalogSequence.Forward(otherPack.AbilityControl.Abilities))
        {
            if (slot.Entry is not null)
            {
                live.Add(slot.Entry);
            }
        }

        Assert.Same(otherStrike, Assert.Single(live));
        otherPack.Dispose();
    }
}
