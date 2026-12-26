// Translated from AoWTC.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Combat;

using Aow.Game.Draw.Images;

using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Draw;

// Position. Index. ImageIndex. Images. Direction
public sealed class UnitPositionHexSprite(CustomNode? owner) : SingleHexSprite(owner)
{

    // AoWTC.pas:5016
    public new const int ClassId = 2_228_483;

    private sbyte _position;
    private sbyte _index;
    private int _imageIndex;
    private CustomImageLibrary? _images;
    private int _direction = 1;

    // AoWTC.pas:5060
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        _position = persister.Narrow<sbyte>("Position", persister.UnsignedByte(name: "Position", value: _position));
        _index = persister.Narrow<sbyte>("Index", persister.UnsignedByte(name: "Index", value: _index));
        _direction = persister.Byte("Direction", value: _direction.TruncateToByte());
    }

    // AoWTC.pas:5021
    public override int Level => 27;

    // AoWTC.pas:5074
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        HexGeometry.HexToPixel(Owner.HexX, Owner.HexY, out int x, out int y);
        int surfaceY = TacticalArithmetic.Subtract(y, right: pixelYSurface, procedure: "TUnitPositionHS.Show");
        int imageY = TacticalArithmetic.Subtract(surfaceY, right: 8, procedure: "TUnitPositionHS.Show");
        int surfaceX = TacticalArithmetic.Subtract(x, right: pixelXSurface, procedure: "TUnitPositionHS.Show");
        int imageX = TacticalArithmetic.Subtract(surfaceX, right: 8, procedure: "TUnitPositionHS.Show");
        ImageDraw.Required(_images, index: _imageIndex).ShowClipped(imageX, imageY, lockedSurface);
    }

    // AoWTC.pas:5031
    public override void Activate()
    {
        base.Activate();
        GameEngine engine = GetEngine();
        CombatMap combatMap = engine.CombatMap;
        if (combatMap.Status.Contains(HexSpriteMapStatuses.Editting) && combatMap.UnitPositions.ValidatePosition(ref _position, ref _index))
        {
            MapCoordinate packMapCoordinate = HexGeometry.PackMapCoordinate(y: HexY, x: HexX, mapLevel: 0);
            combatMap.UnitPositions.SetUnitPosition(_position, _index, unitPosition: new UnitPosition(Location: packMapCoordinate, Facing: 0));
            _images = engine.GamePack.ImageLibraryManager.LinkToImageLibrary(ImageLibraryManagerCategories.Disk, fileName: "TCUNITS.ILB");
            UpdateImageIndex();
        }
        else
        {
            MapCoordinate location = new(X: HexX, Y: HexY, MapLevel: 0);
            engine.CombatMap.UnitPositions.SetUnitPosition(_position, _index, unitPosition: new UnitPosition(Location: location, Facing: (byte)_direction));
            Dispose();
        }
    }

    // AoWTC.pas:5049
    public override void Deactivate()
    {
        if (Activated() && Owner.Owner.Map.Status.Contains(HexSpriteMapStatuses.Editting))
        {
            GameEngine engine = GetEngine();
            engine.GamePack.ImageLibraryManager.ReleaseImageLibrary(ImageLibraryManagerCategories.Disk, fileName: "TCUNITS.ILB");
            // The battle can be over before the position goes.
            if (engine.CombatMapOrNull is not { } combatMap)
            {
                base.Deactivate();
                return;
            }

            UnitPosition positionForX = combatMap.UnitPositions.GetUnitPosition(_position, _index);
            int hexX = HexX;
            bool isHere = positionForX.Location.X == hexX;
            if (isHere)
            {
                UnitPosition positionForY = combatMap.UnitPositions.GetUnitPosition(_position, _index);
                int hexY = HexY;
                isHere = positionForY.Location.Y == hexY;
            }

            if (isHere)
            {
                combatMap.UnitPositions.SetUnitPosition(_position, _index, unitPosition: UnitPosition.None);
            }
        }

        base.Deactivate();
    }

    // AoWTC.pas:5068
    public override bool CanPlace(MapContainer map, int hexX, int hexY, int hexLevel) => map.GetField(hexX, hexY, hexLevel).FindOwnedChild(ClassId) is null && GetEngine().CombatMap.UnitPositions.ValidatePosition(ref _position, ref _index);

    // AoWTC.pas:5026
    public void UpdateImageIndex() => _imageIndex = (_position * 8) + _index;
}
