using Aow.Engine.Nodes;
using Aow.Game.Host;

namespace Aow.Game.Tests;

[Collection("Engine")]
[EngineState]
public sealed class AddressPhaseTests
{
    // The holder leads each read to the hooks of the engine under test.
    private sealed class Addressed : EngineObject, IAddressed
    {
        internal Addressed(int address)
            : base(null)
        {
            Holder = EngineFixture.Engine;
            Address = address;
        }

        public int Address { get; }
    }

    [Fact]
    public void PinnedPhaseReachesEveryAddressRead()
    {
        const int address = 677;
        // The stand-in differs from the pin, so each reader shows which of the two it takes:
        // AnimationOffset reads the stand-in, every other reader the pinned address.
        const int standIn = 1_000;
        Addressed instance = new(standIn);
        try
        {
            EngineFixture.Engine.Hooks.PinnedAddress = address;
            EngineFixture.Engine.Hooks.AddressAnimationPhase = 0;
            EngineFixture.Engine.Hooks.WaterVariantPhase = 0;
            Assert.Equal(address, FrameFixtureInputs.Address(instance));
            Assert.Equal(0, FrameFixtureInputs.Address(null));
            // Looped frames take the capture phase and ignore the address.
            Assert.Equal(0, FrameFixtureInputs.AnimationOffset(instance));
            // Water and raised-terrain variants take the shared capture phase.
            Assert.Equal(0, FrameFixtureInputs.WaterBasePhase(instance));
            Assert.Equal(0, FrameFixtureInputs.TextureVariant(instance));
            // Combat edges stay on the address when the water phase is pinned.
            Assert.Equal(2, FrameFixtureInputs.CombatTextureVariant(instance));

            EngineFixture.Engine.Hooks.AddressAnimationPhase = null;
            EngineFixture.Engine.Hooks.WaterVariantPhase = null;
            Assert.Equal((standIn >>> 2) & 65535, FrameFixtureInputs.AnimationOffset(instance));
            Assert.Equal(84, FrameFixtureInputs.WaterBasePhase(instance));
            Assert.Equal(0, FrameFixtureInputs.WaterBasePhase(null));
            Assert.Equal(2, FrameFixtureInputs.TextureVariant(instance));
            Assert.Equal(2, FrameFixtureInputs.PhaseModulo(instance, divisor: 3));
            Assert.Equal(5, FrameFixtureInputs.PhaseModulo(instance, divisor: 7));
            Assert.Equal(5, FrameFixtureInputs.ShimmerOffset(instance, frame: 4));
            Assert.Equal(4, FrameFixtureInputs.ArmyStagger(instance));
            Assert.Equal(0, FrameFixtureInputs.ArmyStagger(null));
            Assert.Equal(2, FrameFixtureInputs.FieldFrameOffset(instance));
        }
        finally
        {
            EngineFixture.Engine.Hooks.PinnedAddress = null;
            EngineFixture.Engine.Hooks.AddressAnimationPhase = null;
            EngineFixture.Engine.Hooks.WaterVariantPhase = null;
        }
    }
}
