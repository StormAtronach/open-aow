// Map field scanner icon query (#349 group M5: 0x110C).

namespace Aow.Game.World.Map;

/// <summary>
/// A sprite on a map field that contributes to a <see cref="ScannerIconQuery"/> during a
/// <see cref="MapField"/> walk. Topmost implementers declare <c>AddScannerIcon</c> as
/// <c>public virtual</c> and subclasses override it.
/// </summary>
public interface IScannerIconSource
{
    /// <summary>Adds this sprite's scanner icon bits or counts into <paramref name="query"/> on <paramref name="visit"/>.</summary>
    void AddScannerIcon(ScannerIconQuery query, MapFieldVisit visit) { }
}
