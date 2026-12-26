using Aow.Engine.Nodes;
using Aow.Rtl;

namespace Aow.Game.Host;

/// <summary>
/// The phases a frame capture replaces. The capture sets them in the <see cref="EngineHooks"/> of its
/// engine. Address reads the object's address stand-in (issue 417) unless a unit test pins one value. The
/// looped frame offset reads the same stand-in unless the capture replaces it.
/// </summary>
public static class FrameFixtureInputs
{
    // The hooks of the engine the object belongs to. A stand-in outside the engine tree has none.
    private static EngineHooks? HooksOf(IAddressed? instance) => (instance as EngineObject)?.FindEngine()?.Hooks;

    // The value the original read from the object address. Null reads as 0.
    public static int Address(IAddressed? instance) => instance is null ? 0 : HooksOf(instance)?.PinnedAddress ?? ObjectAddress.Of(instance);

    // The capture replaces the shifted offset. Ordinary play uses the address stand-in, which stays fixed for one object.
    public static int AnimationOffset(IAddressed instance) => HooksOf(instance)?.AddressAnimationPhase ?? ((ObjectAddress.Of(instance) >>> 2) & 0xFFFF);

    public static int WaterBasePhase(IAddressed? owner) => HooksOf(owner)?.WaterVariantPhase ?? (Address(owner) >>> 3);

    public static int TextureVariant(IAddressed instance) => HooksOf(instance)?.WaterVariantPhase ?? ((Address(instance) >>> 8) & 0b0011);

    // Combat edges stay on the address. The water capture does not cover them.
    public static int CombatTextureVariant(IAddressed instance) => (Address(instance) >>> 8) & 0b0011;

    public static int PhaseModulo(IAddressed instance, int divisor) => Address(instance) % divisor;

    public static int ShimmerOffset(IAddressed instance, int frame) => ((frame % 10 * 2) + Address(instance)) % 20;

    public static int ArmyStagger(IAddressed? unit) => (Address(unit) >>> 3) & 0b0111;

    public static int FieldFrameOffset(IAddressed field) => (Address(field) >>> 8) & 0xF;
}
