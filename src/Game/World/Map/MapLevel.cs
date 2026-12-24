// Translated from HSEngine.pas and AoWE.pas.
using System.Globalization;
using Aow.Engine;

using Aow.Engine.Nodes;

namespace Aow.Game.World.Map;

// A map level owns its fields in row order. The fields are its children.
// Field size and neighbour offsets keep the recovered layout values.
public partial class MapLevel(CustomNode? owner) : CustomNode(owner), IOwned<MapContainer>, IOwnedSink<MapContainer>, IEngineAttachment, IMapRelease, IMapValidation
{

    // The container the level belongs to. AcceptsOwner admits only a container, so the cast never
    // fails.
    public new MapContainer Owner => GetOwner<MapContainer>();

    protected sealed override bool AcceptsOwner(CustomNode owner) => owner is MapContainer;

    void IOwnedSink<MapContainer>.SetOwner(MapContainer owner) => SetOwner(owner);

    // AoWHSMap.PAS (TAoWMapLevel). HSEngine.pas:2837 gives the engine level 65794.
    public new const int ClassId = 131_091;
    private int _count;

    protected internal GameEngine? Engine { get; private set; }

    // The index offset in the field array of each hex direction, per row parity. HSEngine.pas
    // stores byte offsets into its raw allocation, the managed array counts fields.
    public int[][] HexNumberOffsets { get; } = [new int[8], new int[8]];

    // HSEngine.pas:2925. Before the activation message the level reaches the engine as any node does.
    public override GameEngine GetEngine() => Engine ?? base.GetEngine();

    // HSEngine.pas:2913. A level takes its engine and map and passes the attach no further: the
    // container reaches the fields itself.
    public virtual NodeWalk AttachToEngineBeforeChildren(GameEngine engine)
    {
        Engine = engine;
        MapContainer = Owner;
        Map = MapContainer.Map;
        return NodeWalk.StopBelow;
    }

    // HSEngine.pas:2913. A level destroys its sprites and passes the release no further.
    public virtual NodeWalk ReleaseMapBeforeChildren()
    {
        DestroyHexSprite();
        return NodeWalk.StopBelow;
    }

    // The rows of border terrain that the editor writes on each side (StrategicMap.InitializeMapLevel).
    private const int BorderWidth = 6;

    /// <summary>
    /// The outer six rows on every side of a level are border terrain, as the editor writes them. The path search, a
    /// bridge and other walks from a hex inside step off the map without them (deviations.md section 148).
    /// </summary>
    public virtual NodeWalk ValidateMapBeforeChildren(MapValidationReport report)
    {
        int openCount = 0;
        MapCoordinate first = MapCoordinate.None;
        for (int y = 0; y < Height; y++)
        {
            bool isInnerRow = y >= BorderWidth && y < Height - BorderWidth;
            for (int x = 0; x < Width; x++)
            {
                if (isInnerRow && x >= BorderWidth && x < Width - BorderWidth)
                {
                    continue;
                }

                if (GetField(x, y).TerrainNumber != (int)TerrainType.Border)
                {
                    openCount += 1;
                    first = openCount == 1 ? new MapCoordinate((sbyte)x, (sbyte)y, (sbyte)HexLevel) : first;
                }
            }
        }

        if (openCount > 0)
        {
            _ = report.Messages.Add(string.Create(CultureInfo.InvariantCulture, handler: $"Level {HexLevel}: the edge of the map has hexes without border terrain, {openCount} in all, the first at ({first.X}, {first.Y})"));
            report.Fail();
        }

        return NodeWalk.Continue;
    }

    // HSEngine.pas:2935
    public override void SetChild(int index, EngineObject? child) => throw new InvalidOperationException("Cannot set child in TMapLevel");

    // HSEngine.pas:2950
    public override int GetCount() => _count;

    // HSEngine.pas:2945
    public override int RemoveChild(EngineObject? child) => throw new InvalidOperationException("Cannot remove from TMapLevel");

    // HSEngine.pas:2940
    public override int AddChild(EngineObject? child) => throw new InvalidOperationException("Cannot add child to TMapLevel");

    // HSEngine.pas:3140
    public virtual void New(NewHexSpriteMapSettings settings)
    {
        Clear();
        try
        {
            CreateMapFieldList(settings.Width, settings.Height);
        }
        catch
        {
            Clear();
            throw;
        }
    }

    // AoWHSMap.PAS:231. HSEngine.pas:2842 names the engine field class, which the fold made the same class.
    public virtual EngineClass MapFieldClass() => EngineClass.Of<MapField>();

    public int HexLevel { get; set; }
    public int Width { get; private set; }
    public int Height { get; private set; }
    // The load or the attachment to the engine sets both before anything stands on the level.
    public MapContainer MapContainer { get; private set; } = null!;
    public GameMap Map { get; private set; } = null!;
    public int MapFieldClassId { get; } = 65_793;
    public ReadOnlySpan<MapField> Fields => _fields;

    public sealed class FieldAccessor(MapLevel target)
    {
        public MapField this[int X, int Y] => target.GetField(X, Y);
    }

    public FieldAccessor Field => new(this);
}
