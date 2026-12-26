using System.Text;
using Aow.Formats.Json;
using Aow.Formats.Original;
using Aow.Formats.Schema;
using Aow.Formats.Tree;

namespace Aow.Formats.Mapping;

/// <summary>Writes the cells of one map level, see <see cref="LevelDocument"/>.</summary>
internal sealed class LevelWriter
{
    // The characters of the stored marks of a cell, three bits.
    private const string StoredMarks = "01234567";

    private readonly GridNode _grid;
    private readonly DocumentSite _site;
    private readonly DocumentNodePath _path;
    private readonly SchemaClass _fieldClass;
    private readonly SchemaProperty _sprites;
    private readonly CellClasses _classes;
    private readonly LegendEntry?[][] _layers;
    private readonly CellMarks _marks;
    private readonly int[] _flags;
    private readonly bool[] _isStoredZero;
    private readonly JsonArray _things = new();

    /// <param name="grid">The cells of the level.</param>
    /// <param name="fieldClass">The class of a cell.</param>
    /// <param name="site">The site of the member that holds the grid.</param>
    internal LevelWriter(GridNode grid, SchemaClass fieldClass, DocumentSite site)
    {
        _grid = grid;
        _site = site;
        _path = site.Holder!.Path;
        _fieldClass = fieldClass;
        _sprites = fieldClass.PropertyByName(LevelDocument.Sprites)!;
        _classes = new CellClasses(site.Schema, levelClass: site.OwnerClass!);
        _layers = [.. _classes.Layers.Select(_ => new LegendEntry?[grid.Fields.Count])];
        _marks = new CellMarks(_classes, grid.Width, grid.Height);
        _flags = new int[grid.Fields.Count];
        _isStoredZero = new bool[grid.Fields.Count];
    }

    internal void Write(JsonObject json, Residue residue)
    {
        JsonArray cells = WriteCells();
        for (int layer = 0; layer < _layers.Length; layer++)
        {
            List<LegendEntry> entries = _classes.Legend(layer);
            if (entries.Count != 0)
            {
                _ = json.Add(_classes.Layers[layer], WriteLayer(entries, cells: _layers[layer]));
            }
        }

        WriteExplored(json);
        if (CellPicture.Write(_flags, _grid.Width, _grid.Height, bit: LevelDocument.ViewedBit) is { } viewed)
        {
            _ = json.Add(LevelDocument.Viewed, viewed);
        }

        if (_things.Items.Count != 0)
        {
            _ = json.Add(LevelDocument.Things, _things);
        }

        if (cells.Items.Exists(static row => ((JsonArray)row).Items.Exists(static cell => ((JsonArray)cell).Items.Count != 0)))
        {
            _ = json.Add(LevelDocument.Cells, cells);
        }

        WriteMarks(residue);
    }

    // The things of the level go to their list. The result is the list of each cell of a level without layers.
    private JsonArray WriteCells()
    {
        JsonArray rows = new();
        for (int y = 0; y < _grid.Height; y++)
        {
            JsonArray row = new();
            for (int x = 0; x < _grid.Width; x++)
            {
                int index = (y * _grid.Width) + x;
                IReadOnlyList<TreeValue> sprites = ReadField(index, x, y);
                foreach (TreeValue sprite in sprites)
                {
                    _marks.Add(sprite, x, y);
                }

                if (_layers.Length != 0)
                {
                    WriteSprites(sprites, first: TakeLayers(sprites, index, x, y), x, y, list: _things);
                    continue;
                }

                JsonArray cell = new();
                WriteSprites(sprites, first: 0, x, y, list: cell);
                _ = row.Add(cell);
            }

            if (_layers.Length == 0)
            {
                _ = rows.Add(row);
            }
        }

        return rows;
    }

    /// <summary>Checks one cell, takes its flags and gives its objects.</summary>
    private IReadOnlyList<TreeValue> ReadField(int index, int x, int y)
    {
        ObjectNode field = _grid.Fields[index];
        if (field.ClassName is not null || field.Slot is not null)
        {
            throw _site.AtCell(x, y).Fail(Codes.ReservedMember, message: "A cell has no class and no slot.");
        }

        IReadOnlyList<TreeValue> sprites = [];
        foreach ((string name, TreeValue value) in field.Members)
        {
            if (name == LevelDocument.Sprites)
            {
                sprites = value is SequenceNode list ? list.Items : throw _site.AtCell(x, y).Mismatch($"{name} is a sequence of created objects.");
            }
            else if (name == LevelDocument.Flags)
            {
                _flags[index] = value is IntegerNode { Value: >= 0 and <= ushort.MaxValue } flags ? (int)flags.Value : throw _site.AtCell(x, y).Mismatch($"{name} is an integer of two bytes.");
                _isStoredZero[index] = _flags[index] == 0;
            }
            else
            {
                throw _site.AtCell(x, y).Fail(Codes.UnknownMember, message: $"Class {_fieldClass.Name} has no member \"{name}\".", value: name);
            }
        }

        return sprites;
    }

    // The layers lie in their order below the things. An object out of that order is a thing, and
    // so is everything above it. The result is the position of the first thing.
    private int TakeLayers(IReadOnlyList<TreeValue> sprites, int index, int x, int y)
    {
        int highest = CellClass.NoLayer;
        for (int i = 0; i < sprites.Count; i++)
        {
            if (sprites[i] is not ObjectNode { ClassName: { } className, Slot: null } node
                || _classes.Get(className) is not { } cellClass || cellClass.Layer <= highest
                || cellClass.EntryOf(node, x, y) is not { } entry)
            {
                return i;
            }

            highest = cellClass.Layer;
            _layers[highest][index] = entry;
        }

        return sprites.Count;
    }

    private void WriteSprites(IReadOnlyList<TreeValue> sprites, int first, int x, int y, JsonArray list)
    {
        if (first == sprites.Count)
        {
            return;
        }

        bool isThing = list == _things;
        DocumentNodePath path = isThing ? _path.Member(LevelDocument.Things) : _path.Member(LevelDocument.Cells).Item(y).Item(x);
        DocumentSite site = _site.AtCell(x, y).For(_sprites, parent: _grid.Fields[(y * _grid.Width) + x], ownerClass: _fieldClass);
        for (int i = first; i < sprites.Count; i++)
        {
            JsonMember? place = isThing ? new JsonMember(LevelDocument.Place, new JsonArray().Add(new JsonInteger(x)).Add(new JsonInteger(y))) : null;
            _ = list.Add(((CreatedObjectCodec)_sprites.Codec).WriteItem(sprites[i], site: site.At(path.Item(list.Items.Count), element: false), key: place));
        }
    }

    private JsonObject WriteLayer(List<LegendEntry> entries, LegendEntry?[] cells)
    {
        LegendEntry.GiveCodes(entries);
        JsonObject legend = new();
        foreach (LegendEntry entry in entries)
        {
            JsonObject kind = new JsonObject().Add("$class", new JsonString(entry.Class.Name));
            _ = legend.Add(entry.Code, entry.ResourceId == 0 ? kind : kind.Add(CellClass.Kind, new JsonInteger(entry.ResourceId)));
        }

        // The codes stand below each other, so the rows show the map.
        int codeLength = entries.Max(static entry => entry.Code.Length);
        JsonArray rows = new();
        StringBuilder row = new();
        for (int y = 0; y < _grid.Height; y++)
        {
            _ = row.Clear();
            int spaces = 0;
            foreach (LegendEntry? entry in cells.AsSpan(y * _grid.Width, length: _grid.Width))
            {
                _ = row.Append(' ', repeatCount: spaces);
                _ = entry is null ? row.Append(CellPicture.Nothing) : row.Append(entry.Code);
                spaces = codeLength + 1 - (entry?.Code.Length ?? 1);
            }

            _ = rows.Add(new JsonString(row.ToString()));
        }

        return new JsonObject().Add(LevelDocument.Legend, legend).Add(LevelDocument.Rows, rows);
    }

    private void WriteExplored(JsonObject json)
    {
        JsonObject explored = new();
        for (int player = 0; player < LevelDocument.Players; player++)
        {
            if (CellPicture.Write(_flags, _grid.Width, _grid.Height, bit: 1 << player) is { } picture)
            {
                _ = explored.Add(LevelDocument.PlayerName(player), picture);
            }
        }

        if (explored.Members.Count != 0)
        {
            _ = json.Add(LevelDocument.Explored, explored);
        }
    }

    // The load gives the marks again, so only a mark that the objects do not give is residue.
    private void WriteMarks(Residue residue)
    {
        bool isOwn = false;
        for (int i = 0; i < _flags.Length && !isOwn; i++)
        {
            isOwn = Mark(i) != CellPicture.Nothing;
        }

        if (isOwn)
        {
            residue.Add(_site.Property!.Name, new JsonObject().Add(LevelDocument.Marks, CellPicture.Write(_grid.Width, _grid.Height, character: Mark)));
        }
    }

    private char Mark(int index)
    {
        int stored = _flags[index] >> MoveMarks.Shift;
        return _isStoredZero[index] ? LevelDocument.StoredZero : stored == _marks[index] ? CellPicture.Nothing : StoredMarks[stored];
    }
}
