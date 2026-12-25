// Translated from HSEngine.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Graphics;
using Aow.Rtl;

namespace Aow.Game.World;

// the resource of map objects. FEngine (set by the engine activation message),
// _showPriorityOffset (id 4), _imageLibrary (id 8), _imageSequenceList (nil without complex
// images. ids 9, 10), _terrainList (id 7), _level (id 5), _name (id 6)
public class MapObjectResource : EngineResource, IEngineAttachment, IEditorDropTarget, IEditorPlacement
{
    public new const int ClassId = 65_876;

    public MapObjectResource(CustomNode? owner) : base(owner)
    {
        TerrainList = new TerrainList();
        ImageLibrary = new ImageLibrary(null);
        SetLevel(26);
    }

    private int _level;

    // MAPOBJ.PAS:391
    public override void Dispose()
    {
        ImageLibrary.Dispose();
        ImageSequenceList?.Dispose();

        base.Dispose();
    }

    // MAPOBJ.PAS:405
    public override int ClassVersion() => 1;

    // MAPOBJ.PAS:400. Before the activation message the resource reaches the engine as any node does.
    public override GameEngine GetEngine() => EngineOrNull ?? base.GetEngine();

    // MAPOBJ.PAS:470
    public override void PersistFields(IPersister persister)
    {
        bool isComplex = default;
        base.PersistFields(persister);
        ShowPriorityOffset = persister.Int32("ShowPriorityOffset", value: ShowPriorityOffset);
        _level = persister.Byte("Level", value: _level.TruncateToByte());
        Name = persister.String("Name", value: Name);
        persister.TerrainList(name: "TerrainList", list: TerrainList);
        _ = ImageLibrary.ReduceCount();
        persister.ImageLibrary(name: "ImageLibrary", library: ImageLibrary);
        if (persister.Loading)
        {
            isComplex = persister.Boolean("Complex", value: isComplex);
            if (isComplex)
            {
                ImageSequenceList ??= new ImageSequenceList(null, ImageLibrary);
            }
            else
            {
                ImageSequenceList?.Dispose();
                ImageSequenceList = null;
            }
        }
        else
        {
            isComplex = ImageSequenceList is not null;
            isComplex = persister.Boolean("Complex", value: isComplex);
        }

        if (isComplex)
        {
            persister.ImageSequences(name: "ImageSequenceList", list: ImageSequenceList);
        }
    }

    // MAPOBJ.PAS:620
    public virtual void AttachToEngineAfterChildren(GameEngine engine)
    {
        Engine = engine;
        ImageLibrary.GameEngine = engine;
        if (ImageSequenceList is not null)
        {
            ImageSequenceList.ImageLibraryManager = Engine.GamePack.ImageLibraryManager;
            ImageSequenceList.LinkToImageLibrary();
        }
    }

    // MAPOBJ.PAS:633
    public virtual void EditDropAfterChildren(EditorDrop drop) => EditDrop(drop);

    // MAPOBJ.PAS:635
    public virtual void PlaceOptionsAfterChildren(PlaceOptionsQuery query) => query.Options = PlaceOptions.ShowPlaceHexSprite;

    // MAPOBJ.PAS:586
    // { The resource was dropped on the map (message $10005): fill the hexagons in BrushRadius rings
    //   around the drop point with its users, clearing the terrain first when IsOverwriting is set }
    public void EditDrop(EditorDrop drop)
    {
        bool isPlaced = true;
        MapContainer map = drop.Map;
        int hexLevel = drop.Level;
        int radius = drop.BrushRadius;
        HexGeometry.PixelToHex(drop.PixelX, vertical: drop.PixelY, out int hexX, out int hexY);
        bool isOverwriting = drop.IsOverwriting;
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, hexX, hexY, radius: 0);
        while (walk.Radius <= radius)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < map.Width && walk.Y < map.Height)
            {
                if (isOverwriting)
                {
                    ClearTerrain(walk.X, walk.Y, hexLevel);
                }

                // The editor drops the resource on the map that the engine runs.
                isPlaced = isPlaced && PlaceResourceUser(Engine.HexSpriteMap!, walk.X.TruncateToSByte(), walk.Y.TruncateToSByte(), hexLevel.TruncateToSByte()) is not null;
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        drop.IsPlaced = isPlaced;
    }

    public virtual NodeWalk RegisterWithControlsBeforeChildren() => NodeWalk.Continue;

    public virtual void RegisterWithControlsAfterChildren()
    {
    }

    // MAPOBJ.PAS:450
    public virtual LibraryImage? GetCellImage()
    {
        int index = 0;
        LibraryImage? result = null;
        while (index != ImageLibrary.Count && result is null)
        {
            result = ImageLibrary.Get(index);
            index += 1;
        }

        return result is null && ImageSequenceList is not null ? ImageSequenceList.GetPreviewImage() : result;
    }

    // MAPOBJ.PAS:465
    public virtual void SetCellImage(LibraryImage image) => ImageLibrary.SetImage(0, image: image);

    // MAPOBJ.PAS:525
    // The user class is a map object. Another class throws, and a class id of zero stays null.
    public override MapObject? CreateResourceUser()
    {
        int id = ResourceUserClassId();
        if (id == 0)
        {
            return null;
        }

        MapObject mapObject = Engine.CreateEngineObject<MapObject>(id, owner: null);
        mapObject.SetResource(this);
        mapObject.ResourceLinked = true;
        return mapObject;
    }

    // MAPOBJ.PAS:420
    public virtual void Draw(Canvas canvas, Rect rectangle, BlitMode mode, int scaleX, int scaleY, Color backgroundColor, Color color)
    {
        Rect drawRectangle = default;
        int index = 0;
        LibraryImage? image = null;
        while (index != ImageLibrary.Count && image is null)
        {
            image = ImageLibrary.Get(index);
            index += 1;
        }

        if (image is null && ImageSequenceList is not null)
        {
            index = 0;
            ImageSequence? sequence = null;
            while (index != ImageSequenceList.Count && sequence is null)
            {
                sequence = ImageSequenceList.GetImageSequence(index);
                if (sequence is null)
                {
                    index += 1;
                }
            }

            BlitImageSequence(canvas, sequence, frame: 0, rectangle, mode, scaleX, scaleY, backgroundColor, color, selected: false, in drawRectangle);
        }
        else
        {
            LibraryDrawing.BlitLibraryImage(canvas, image, rectangle, mode, scaleX, scaleY, backgroundColor: backgroundColor, color, selected: false, in drawRectangle);
        }
    }

    // MAPOBJ.PAS:550
    public virtual void SetLevel(int value)
    {
        _level = value;
        CalculateShowPriorityOffset(16, 32, _level);
    }

    // MAPOBJ.PAS:556
    public virtual MapObject? PlaceResourceUser(GameMap hexSpriteMap, int hexX, int hexY, int hexLevel)
        => PlaceCreatedUser(hexSpriteMap, hexX, hexY, hexLevel);

    // Places the object this resource creates. A subclass that adjusts the placed object calls this
    // and then the adjustment, so the typed form does not re-enter that override.
    protected MapObject? PlaceCreatedUser(GameMap hexSpriteMap, int hexX, int hexY, int hexLevel)
    {
        // A resource that is placed has a user class.
        MapObject result = CreateResourceUser()!;
        HexGeometry.HexToPixel(hexX, hexY, out int pixelX, out int pixelY);
        pixelX += 16;
        pixelY += 16;
        if (!hexSpriteMap.Place(result, pixelX, pixelY, L: hexLevel))
        {
            result.Dispose();
            return null;
        }

        return result;
    }

    // The created user has the caller's class. Another class throws, and null stays null.
    protected T? PlaceCreatedUser<T>(GameMap hexSpriteMap, int hexX, int hexY, int hexLevel)
        where T : MapObject
        => (T?)PlaceCreatedUser(hexSpriteMap, hexX, hexY, hexLevel);

    // The resource's user class selects the map object. Another class throws, and null stays null.
    public T? PlaceResourceUser<T>(GameMap hexSpriteMap, int hexX, int hexY, int hexLevel)
        where T : MapObject
        => (T?)PlaceResourceUser(hexSpriteMap, hexX, hexY, hexLevel);

    // MAPOBJ.PAS:545
    public virtual void CalculateShowPriorityOffset(int dX, int dY, int level) => ShowPriorityOffset = dX + (level << 26) + (dY << 13);

    // The control of this resource kind, null for a resource with none. Hexagon resources answer
    // the hexagon control, road resources the road control.
    public virtual MapObjectResourceTerrainControl? TerrainControl => null;

    // MAPOBJ.PAS:507
    public void ShowComplexImage(int x, int y, in LockedSurface lockedSurface, int index, uint offset)
    {
        // An index below 0 is in front of the list (docs/specs/deviations.md section 56).
        if (index < 0)
        {
            return;
        }

        // The drawing calls this only for a resource with image sequences.
        ImageSequence? sequence = index < ImageSequenceList!.Count ? ImageSequenceList.List[index] : null;

        while (sequence is not null)
        {
            // The scene of the map that the engine runs draws this image.
            int frame = sequence.GetFrameIndex(Engine.HexSpriteMap!.Frame, offset: (int)offset);
            if (frame != -1)
            {
                ImageDraw.Required(sequence.ImageLibrary, index: frame).Show(x + sequence.OffsetX, y + sequence.OffsetY, lockedSurface);
            }

            sequence = sequence.Next;
        }
    }

    // MAPOBJ.PAS:571
    public void ClearTerrain(int centerHexX, int centerHexY, int hexLevel)
    {
        int hexX = default;
        int hexY = default;
        for (int hexNumber = TerrainList.Count - 1; hexNumber >= 0; hexNumber--)
        {
            if (TerrainList.GetTerrain(hexNumber).Value is not null)
            {
                HexGeometry.CenterHexNumberToHex(centerHexX, centerHexY, hexNumber: hexNumber, ref hexX, ref hexY);
                // The editor clears the terrain of the map that the engine runs.
                Engine.HexSpriteMap!.ClearTerrain(hexX, hexY, L: hexLevel, radius: 0, terrainType: -1);
            }
        }
    }

    // The engine activates every resource of its game set before the rules read one. A reader that runs
    // before the activation asks EngineOrNull.
    [AllowNull]
    public GameEngine Engine { get => field!; private set; }
    public GameEngine? EngineOrNull => Engine;
    public int ShowPriorityOffset { get; private set; }
    public ImageLibrary ImageLibrary { get; }
    public ImageSequenceList? ImageSequenceList { get; set; }
    public TerrainList TerrainList { get; }
    public int Level { get => _level; init => SetLevel(value); }
    public string Name { get; private set; } = "";

    // MAPOBJ.PAS:415
    public override string ResourceEditName() => "";

    internal static void BlitImageSequence(Canvas canvas, ImageSequence? sequence, int frame, Rect rectangle, BlitMode mode, int scaleX, int scaleY, Color backgroundColor, Color color, bool selected, ref readonly Rect drawRectangle) => throw new NotImplementedException();

}
