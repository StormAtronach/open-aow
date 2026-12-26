using System.Globalization;
using Aow.Formats.Schema;

namespace Aow.Formats.Mapping;

/// <summary>
/// The cells of a map level in a document. The original stores a grid of cells, each with a list of
/// objects and a number of flags. The document has a picture of each layer of plain objects, a
/// picture of what each player explored, and the list of the objects that have a state. A level whose
/// class declares no layers, as the maps of the combat do, has the list of the objects of each cell.
/// </summary>
internal static class LevelDocument
{
    internal const string Explored = "Explored";
    internal const string Viewed = "Viewed";
    internal const string Things = "Things";
    internal const string Cells = "Cells";
    internal const string Legend = "Legend";
    internal const string Rows = "Rows";
    internal const string Marks = "MoveMarks";

    /// <summary>The place of an object of <see cref="Things"/>.</summary>
    internal const string Place = "At";

    /// <summary>In a picture of the move marks, a cell whose flags are stored although they are zero.</summary>
    internal const char StoredZero = 'z';

    /// <summary>The bits of the players in the flags of a cell. The bit of the viewer stands above them.</summary>
    internal const int Players = 12;

    internal const int ViewedBit = 1 << Players;

    internal const string Sprites = "HexSpriteList";
    internal const string Flags = "FieldFlags";

    /// <summary>The members of the document of a level that hold its cells, in their order.</summary>
    internal static IReadOnlyList<string> Members(SchemaClass levelClass)
        => levelClass.Layers.Count == 0 ? [Explored, Viewed, Cells] : [.. levelClass.Layers, Explored, Viewed, Things];

    internal static string PlayerName(int position) => string.Create(CultureInfo.InvariantCulture, handler: $"Player[{position + 1}]");
}
