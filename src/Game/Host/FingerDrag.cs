namespace Aow.Game.Host;

/// <summary>What a finger moves when it starts to move at a point of the image.</summary>
public enum FingerDragTarget
{
    /// <summary>The finger is a mouse with its left button down.</summary>
    Mouse,

    /// <summary>The map follows the finger.</summary>
    Map,

    /// <summary>A list or a text follows the finger, in wheel steps.</summary>
    List,
}

/// <summary>The target of a finger, and for a list the height in pixels of one wheel step.</summary>
public readonly record struct FingerDrag(FingerDragTarget Target, int StepHeight = 0);
