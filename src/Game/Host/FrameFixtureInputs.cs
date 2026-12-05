#nullable enable
using Aow.Rtl;

namespace Aow.Game.Host;

/// <summary>
/// Explicit capture inputs. Address reads the object's address stand-in (issue 417) unless a unit
/// test pins one value. The looped frame offset reads the same stand-in unless the capture replaces it.
/// </summary>
public static class FrameFixtureInputs
{
    public static int? AddressAnimationPhase { get; set; }
    // Water and adjacent raised terrain share the map texture capture phase.
    public static int? WaterVariantPhase { get; set; }
    public static bool Tactical { get; set; }
    public static int? MeasuredFrameRate { get; set; }
    public static Action? TacticalInitialized { get; set; }

    // Unit tests pin one address here. A capture leaves this empty and reads the address stand-in.
    internal static int? PinnedAddress { get; set; }

    // The value the original read from the object address. Null reads as 0.
    public static int Address(IAddressed? instance) => instance is null ? 0 : PinnedAddress ?? ObjectAddress.Of(instance);

    // The capture replaces the shifted offset. Ordinary play uses the address stand-in, which stays fixed for one object.
    public static int AnimationOffset(IAddressed instance) => AddressAnimationPhase ?? ((ObjectAddress.Of(instance) >>> 2) & 0xFFFF);

    public static int WaterBasePhase(IAddressed? owner) => WaterVariantPhase ?? (Address(owner) >>> 3);

    public static int TextureVariant(IAddressed instance) => WaterVariantPhase ?? ((Address(instance) >>> 8) & 0b0011);

    // Combat edges stay on the address. The water capture does not cover them.
    public static int CombatTextureVariant(IAddressed instance) => (Address(instance) >>> 8) & 0b0011;

    public static int PhaseModulo(IAddressed instance, int divisor) => Address(instance) % divisor;

    public static int ShimmerOffset(IAddressed instance, int frame) => ((frame % 10 * 2) + Address(instance)) % 20;

    public static int ArmyStagger(IAddressed? unit) => (Address(unit) >>> 3) & 0b0111;

    public static int FieldFrameOffset(IAddressed field) => (Address(field) >>> 8) & 0xF;
}
