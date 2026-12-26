namespace Aow.Formats.Mapping;

/// <summary>
/// How many levels a map has. Each has a name in the document: the surface, the underground and the
/// depths. The original stores up to 255, and neither its editor nor its interface knows a fourth.
/// </summary>
public static class MapLevels
{
    public const int MaximumCount = 3;

    /// <summary>The refusal of a map with a fourth level.</summary>
    public const string TooMany = "A map has at most three levels.";
}
