// Mutable scanner icon query (#349 group M5: 0x110C).

namespace Aow.Game.World.Map;

/// <summary>Accumulates scanner icon bits and counts across sprites on one map field.</summary>
public sealed class ScannerIconQuery
{
    /// <summary>Combined scanner icon word updated by sprites on the field.</summary>
    public int Value { get; set; }
}
