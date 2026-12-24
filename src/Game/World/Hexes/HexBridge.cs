// Translated from HxBridge.pas.
using Aow.Engine.Nodes;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl.Host;
namespace Aow.Game.World.Hexes;

// _terrain, Direction (-1 invalid), SideA, SideB
public class HexBridge(CustomNode? owner) : AbstractRoad(owner)
{

    // HxBridge.pas:84
    public new const int ClassId = 133_242;

    private int _terrain;

    public int Direction { get; private set; } = -1;

    private readonly List<byte> _sideA = [];
    private readonly List<byte> _sideB = [];

    // HxBridge.pas:77
    public override void Dispose() => base.Dispose();

    // HxBridge.pas:100
    public override FootprintCell<TerrainType> GetTerrain(int index) => index == 0 ? FootprintCell<TerrainType>.FromOriginal(_terrain) : FootprintCell<TerrainType>.Outside;

    // HxBridge.pas:89
    public override int Level => 26;

    // HxBridge.pas:105
    public override int GetShowPriority()
    {
        MapField mapField = Owner;
        int pixelX = (mapField.HexX * 32) + 8;
        int pixelY = ((mapField.HexX & 1) * 16) + (mapField.HexY * 32);

        return 1_744_830_464 + (pixelY << 13) + pixelX + 8;
    }

    // HxBridge.pas:117
    public override void Connect()
    {
        MapLevel level = Owner.Owner;
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, Owner.HexX, Owner.HexY, radius: 1);
        while (walk.Radius <= 1)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height)
            {
                _ = level.GetField(walk.X, walk.Y).AddHexSprite(this, walk.HexNumber);
            }

            // The original advances inside the test, so a neighbour off the map holds it for ever (deviations.md section 119).
            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        base.Connect();
    }

    // HxBridge.pas:135
    public override void Disconnect()
    {
        MapLevel level = Owner.Owner;
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, Owner.HexX, Owner.HexY, radius: 1);
        while (walk.Radius <= 1)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height)
            {
                _ = level.GetField(walk.X, walk.Y).RemoveHexSprite(this);
            }

            // Section 119, as in Connect.
            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        base.Disconnect();
    }

    // The resource gives the terrain. A terrain change replaces the resource, and the original keeps the old
    // terrain until the next load (HxBridge.pas:327), so a bridge that freezes answers water and the ice
    // under it gets no timer (deviations.md section 146).
    public override void SetResource(MapObjectResource value)
    {
        base.SetResource(value);
        if (!GateSwitches.EmulateOriginalBugs)
        {
            _terrain = value.TerrainList.Terrain[0].ToOriginal();
        }
    }

    // HxBridge.pas:327
    public override void ChangeTerrain(in HexSpriteTerrainInfo message) => base.ChangeTerrain(message);

    // HxBridge.pas:321
    public override void NeighbourTerrainChanged(int hexNumber, in HexSpriteTerrainInfo message)
    {
        UpdateTransitions();
        if (Direction == -1)
        {
            Dispose();
        }
    }

    // HxBridge.pas:186
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        HexGeometry.HexToPixel(Owner.HexX, Owner.HexY, out int pixelX, out int pixelY);
        ImageDraw.Required(base.Resource.ImageLibrary, index: Direction).Show(pixelX - pixelXSurface - 23, pixelY - pixelYSurface - 20, lockedSurface);
    }

    // HxBridge.pas:160
    public override void MoveExclusive(in HexSpriteSenderInfo info)
    {
        if (info.HexNumber != 0)
        {
            int hexX = default;
            int hexY = default;
            MapField mapField;
            if (_sideA.IndexOf((byte)info.HexNumber) != -1)
            {
                for (int i = 0, last = _sideB.Count - 1; i <= last; i++)
                {
                    int sideB = _sideB[i];
                    HexGeometry.CenterHexNumberToHex(Owner.HexX, Owner.HexY, hexNumber: sideB, ref hexX, ref hexY);
                    mapField = GetEngine().StrategicMap.MapContainer.GetField(hexX, hexY, Owner.HexLevel);
                    // A far field with no terrain is not a destination. ExecuteExternalMove treats a cost of -1 as the source points.
                    if (mapField.TerrainNumber >= 0)
                    {
                        ((MoveControl)info.Sender).ExecuteExternalMove(info.MapField, target: mapField, movePoints: ((MoveControl)info.Sender).MovePointTable.CostOf(mapField.TerrainNumber, overlayIndex: mapField.OverlayType.ToOriginal() - MovementTables.FirstOverlay));
                    }
                }
            }
            else
            {
                if (_sideB.IndexOf((byte)info.HexNumber) != -1)
                {
                    for (int i = 0, last = _sideA.Count - 1; i <= last; i++)
                    {
                        int sideA = _sideA[i];
                        HexGeometry.CenterHexNumberToHex(Owner.HexX, Owner.HexY, hexNumber: sideA, ref hexX, ref hexY);
                        mapField = GetEngine().StrategicMap.MapContainer.GetField(hexX, hexY, Owner.HexLevel);
                        if (mapField.TerrainNumber >= 0)
                        {
                            ((MoveControl)info.Sender).ExecuteExternalMove(info.MapField, target: mapField, movePoints: ((MoveControl)info.Sender).MovePointTable.CostOf(mapField.TerrainNumber, overlayIndex: mapField.OverlayType.ToOriginal() - MovementTables.FirstOverlay));
                        }
                    }
                }
            }
        }
    }

    // HxBridge.pas:194
    public override void Activate()
    {
        base.Activate();
        UpdateExclusiveMoves();
    }

    // HxBridge.pas:153
    public override void UpdateMapField(in HexSpriteMapFieldInfo info)
    {
        if (info.HexNumber != 0)
        {
            info.MapField.FieldFlags = info.MapField.FieldFlags | MapField.MoveExclusiveFlag;
        }
    }

    // HxBridge.pas:94
    public override bool LinkToResource(GameEngine engine)
    {
        bool result = base.LinkToResource(engine);
        _terrain = base.Resource.TerrainList.Terrain[0].ToOriginal();
        return result;
    }

    // HxBridge.pas:200
    public override bool CanPlace(MapContainer mapContainer, int hexX, int hexY, int hexLevel)
    {
        MapField mapField = mapContainer.GetField(hexX, hexY, hexLevel);
        return base.CanPlace(mapContainer, hexX, hexY, hexLevel) && (DirectionValid(mapField, direction: 0) || DirectionValid(mapField, direction: 1) || DirectionValid(mapField, direction: 2));
    }

    // HxBridge.pas:209
    public override bool PlaceHex(MapContainer mapContainer, int hexX, int hexY, int hexLevel)
    {
        MapField mapField = mapContainer.GetField(hexX, hexY, hexLevel);
        HexSprite? road = mapField.FindHexSprite(typeof(AbstractRoad));
        road?.Dispose();

        CustomNode? previous = OwnerOrNull;
        Owner = mapField;
        Status |= MapObjectStatuses.PlacedOnMap;
        // A field without a terrain yet gives -1, as the original reads it (HxBridge.pas:209).
        _terrain = mapField.TryGetTerrain(out TerrainType terrain) ? terrain.ToOriginal() : -1;
        // { Original bug: refresh the old owner's owner as a map field. }
        // FOwner lives on TEObject, so the old owner has it. A nil owner or a non-field owner is undefined in the original, so skip it.
        if (previous?.Owner is MapField field)
        {
            field.UpdateOverlayType();
        }

        mapField.UpdateOverlayType();
        mapContainer.Map.InvalidateStaticScene(hexX, hexY, hexLevel);
        UpdateTransitions();
        return Direction != -1;
    }

    // HxBridge.pas:309
    public override void UpdateTransitions()
    {
        if (Direction == -1 || !DirectionValid(Owner, Direction))
        {
            if (DirectionValid(Owner, direction: 1))
            {
                Direction = 1;
            }
            else
            {
                if (DirectionValid(Owner, direction: 2))
                {
                    Direction = 2;
                }
                else
                {
                    if (DirectionValid(Owner, direction: 0))
                    {
                        Direction = 0;
                    }
                    else
                    {
                        if (GetEngine().StrategicMap.Status.Contains(HexSpriteMapStatuses.Editting))
                        {
                            Direction = -1;
                        }
                    }
                }
            }

            UpdateExclusiveMoves();
        }
    }

    // HxBridge.pas:229
    public bool DirectionValid(MapField mapField, int direction)
    {
        int hexX = default;
        int hexY = default;
        MapLevel level = mapField.Owner;
        HexGeometry.CenterHexNumberToHex(mapField.HexX, mapField.HexY, hexNumber: direction + 1, ref hexX, ref hexY);
        if (hexX >= 0 && hexY >= 0 && hexX < level.Width && hexY < level.Height)
        {
            if (Land(level.GetField(hexX, hexY)))
            {
                HexGeometry.CenterHexNumberToHex(mapField.HexX, mapField.HexY, hexNumber: direction + 4, ref hexX, ref hexY);
                if (hexX >= 0 && hexY >= 0 && hexX < level.Width && hexY < level.Height)
                {
                    return Land(level.GetField(hexX, hexY));
                }
            }
        }

        return false;
    }

    // HxBridge.pas:246
    public void UpdateExclusiveMoves()
    {
        _sideB.Clear();
        _sideA.Clear();
        if (Direction != -1)
        {
            MapLevel level = Owner.Owner;
            int hexX = Owner.HexX;
            int hexY = Owner.HexY;
            int x = default;
            int y = default;
            switch (Direction)
            {
                case 0:
                    HexGeometry.CenterHexNumberToHex(hexX, hexY, hexNumber: 2, ref x, ref y);
                    if (IsExclusiveSide(level, x, y))
                    {
                        _sideB.Add(2);
                    }

                    HexGeometry.CenterHexNumberToHex(hexX, hexY, hexNumber: 3, ref x, ref y);
                    if (IsExclusiveSide(level, x, y))
                    {
                        _sideB.Add(3);
                    }

                    HexGeometry.CenterHexNumberToHex(hexX, hexY, hexNumber: 5, ref x, ref y);
                    if (IsExclusiveSide(level, x, y))
                    {
                        _sideA.Add(5);
                    }

                    HexGeometry.CenterHexNumberToHex(hexX, hexY, hexNumber: 6, ref x, ref y);
                    if (IsExclusiveSide(level, x, y))
                    {
                        _sideA.Add(6);
                    }

                    break;
                case 1:
                    HexGeometry.CenterHexNumberToHex(hexX, hexY, hexNumber: 3, ref x, ref y);
                    if (IsExclusiveSide(level, x, y))
                    {
                        _sideB.Add(3);
                    }

                    HexGeometry.CenterHexNumberToHex(hexX, hexY, hexNumber: 4, ref x, ref y);
                    if (IsExclusiveSide(level, x, y))
                    {
                        _sideB.Add(4);
                    }

                    HexGeometry.CenterHexNumberToHex(hexX, hexY, hexNumber: 6, ref x, ref y);
                    if (IsExclusiveSide(level, x, y))
                    {
                        _sideA.Add(6);
                    }

                    HexGeometry.CenterHexNumberToHex(hexX, hexY, hexNumber: 1, ref x, ref y);
                    if (IsExclusiveSide(level, x, y))
                    {
                        _sideA.Add(1);
                    }

                    break;
                case 2:
                    HexGeometry.CenterHexNumberToHex(hexX, hexY, hexNumber: 1, ref x, ref y);
                    if (IsExclusiveSide(level, x, y))
                    {
                        _sideB.Add(1);
                    }

                    HexGeometry.CenterHexNumberToHex(hexX, hexY, hexNumber: 2, ref x, ref y);
                    if (IsExclusiveSide(level, x, y))
                    {
                        _sideB.Add(2);
                    }

                    HexGeometry.CenterHexNumberToHex(hexX, hexY, hexNumber: 4, ref x, ref y);
                    if (IsExclusiveSide(level, x, y))
                    {
                        _sideA.Add(4);
                    }

                    HexGeometry.CenterHexNumberToHex(hexX, hexY, hexNumber: 5, ref x, ref y);
                    if (IsExclusiveSide(level, x, y))
                    {
                        _sideA.Add(5);
                    }

                    break;
                default:
                    break;
            }
        }
    }

    // The original reads a neighbour off the map here (HxBridge.pas:246, deviations.md section 119).
    private static bool IsExclusiveSide(MapLevel level, int x, int y)
        => x >= 0 && y >= 0 && x < level.Width && y < level.Height && !Land(level.GetField(x, y));

    private static bool Land(int terrain) => (byte)terrain is not (0 or 6 or 9 or 10 or 13);

    // The land test of a field. A field without a terrain yet reads -1, which counts as land, as in the
    // original (HxBridge.pas:229): a bridge beside such a field in play stays valid.
    private static bool Land(MapField field) => Land(field.TryGetTerrain(out TerrainType terrain) ? terrain.ToOriginal() : -1);

    public new class Resource : AbstractRoadResource
    {
        public Resource(CustomNode? owner) : base(owner) => Level = 10;

        // HxBridge.pas:348
        public new const int ClassId = 133_243;

        // HxBridge.pas:338
        public override int ResourceUserClassId() => HexBridge.ClassId;

        // HxBridge.pas:343
        public override string ResourceEditName() => HexText.BridgeText;

    }
}
