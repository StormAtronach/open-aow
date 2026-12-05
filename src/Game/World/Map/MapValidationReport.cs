using Aow.Rtl;

namespace Aow.Game.World.Map;

/// <summary>
/// What a map validation walk collects: the messages each node adds and whether any node failed
/// (the original message's Value and Data[0], AoWHSMap.PAS:2092). It is mutable because the walk
/// accumulates into it.
/// </summary>
public sealed class MapValidationReport(DelphiStringCollection messages)
{
    /// <summary>The messages the nodes add.</summary>
    public DelphiStringCollection Messages { get; } = messages;

    /// <summary>Whether a node reported that the map is not valid.</summary>
    public bool HasFailed { get; private set; }

    /// <summary>Records that a node found the map not valid.</summary>
    public void Fail() => HasFailed = true;
}
