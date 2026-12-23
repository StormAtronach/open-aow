#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from ILTer.pas.
using Aow.Engine.Nodes;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Session;

using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;
using Aow.Rtl.Host;

namespace Aow.Game.World.Terrain;

// { The ILTer unit of HSEPack.dpl: image library terrain, multi-hexagon objects that show one image
//   per terrain type (TILTerrainMO, ClassID $20186; resource TILTerrainMOR, $20187), and the fixed
//   variant that keeps its terrain type and updates the map terrain instead
//   (TFixedILTerrainMO, $20188; TFixedILTerrainMOR, $20189). }
// _imageIndex, _terrainType
public class ImageLibraryTerrainMapObject(CustomNode owner) : MultiHexMapObject(owner)
{

    // ILTer.pas:79
    public new const int ClassId = 131_462;

    // ILTer.pas:164
    public override FootprintCell<TerrainType> GetTerrain(int index)
    {
        FootprintCell<TerrainType> result = Resource.TerrainList.GetTerrain(index);
        return result.Value is not null ? FootprintCell<TerrainType>.FromOriginal(TerrainType) : result;
    }

    // ILTer.pas:131
    public override bool CanChangeTerrain(in HexSpriteSenderInfo info) => Resource.TerrainList.GetTerrain(info.HexNumber).Value is null || GetMostFrequentMapFieldTerrainType(Owner.Owner, StoredHexX, StoredHexY, defaultValue: TerrainType.TruncateToSByte()) == info.MapField.TerrainNumber;

    // ILTer.pas:152
    public override void ChangeTerrain(in HexSpriteTerrainInfo info)
    {
        if (Resource.TerrainList.GetTerrain(info.HexNumber).Value is not null)
        {
            if (ValidTerrainType(info.TerrainNumber))
            {
                TerrainType = info.TerrainNumber;
                ImageIndex = GetTerrainTypeImage(info.TerrainNumber);
            }
            else
            {
                Dispose();
            }
        }
    }

    // ILTer.pas:140
    public override void TerrainChanged(in HexSpriteTerrainInfo info)
    {
        if (Resource.TerrainList.GetTerrain(info.HexNumber).Value is not null)
        {
            if (ValidTerrainType(info.TerrainNumber))
            {
                TerrainType = info.TerrainNumber;
                ImageIndex = GetTerrainTypeImage(info.TerrainNumber);
            }
            else
            {
                Dispose();
            }
        }
    }

    // ILTer.pas:170
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        // An image index below 0 is in front of the library (docs/specs/deviations.md section 56).
        if (ImageIndex < 0)
        {
            return;
        }

        HexGeometry.HexToPixel(StoredHexX, StoredHexY, out int pixelX, out int pixelY);
        if (Resource.ImageSequenceList is null)
        {
            // The offsets live on the multi-hex resource. Another resource throws, as the old cast did.
            MultiHexMapObjectResource placed = GetResource<MultiHexMapObjectResource>();
            ImageDraw.Required(Resource.ImageLibrary, index: ImageIndex).Show(pixelX - pixelXSurface + placed.ImageOffsetX, pixelY - pixelYSurface + placed.ImageOffsetY, lockedSurface);
        }
        else
        {
            Resource.ShowComplexImage(pixelX - pixelXSurface, pixelY - pixelYSurface, lockedSurface, index: ImageIndex, offset: (uint)(pixelX + pixelY));
        }
    }

    // ILTer.pas:184
    public override bool PlaceOnMap()
    {
        bool result = base.PlaceOnMap();
        if (result)
        {
            TerrainType = GetValidTerrainType(Owner.Owner, StoredHexX, StoredHexY);
        }

        return result;
    }

    // ILTer.pas:191
    public override bool Loaded() => base.PlaceOnMap();

    // ILTer.pas:255
    public override void Activate()
    {
        base.Activate();
        TerrainType = GetValidTerrainType(Owner.Owner, StoredHexX, StoredHexY);
        ApplyStoredTerrainImage();
    }

    // ILTer.pas:196
    public override bool CanPlace(MapContainer mapContainer, int hexX, int hexY, int hexLevel)
    {
        bool canPlaceHere = true;
        int count = Resource.TerrainList.Count;
        TerrainType = GetValidTerrainType(mapContainer.GetMapLevel(hexLevel), hexX, hexY);
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, hexX, hexY, radius: 0);
        while (canPlaceHere && walk.HexNumber < count)
        {
            FootprintCell<TerrainType> terrainType = GetTerrain(walk.HexNumber);
            FootprintCell<OverlayType> overlay = GetOverlay(walk.HexNumber);
            if ((terrainType.Value is not null || overlay.Value is not null) && walk.X >= 0 && walk.Y >= 0 && walk.X < mapContainer.Width && walk.Y < mapContainer.Height)
            {
                HexSprite hexSprite = mapContainer.GetField(walk.X, walk.Y, hexLevel).GetMaxLevelNoneTransparentHexSprite();
                canPlaceHere = hexSprite is null || CanPlaceOnHexSprite(hexSprite);
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        if (canPlaceHere)
        {
            TerrainList terrainList = new();
            terrainList.Assign(Resource.TerrainList);
            for (int i = 0, last = terrainList.Count - 1; i <= last; i++)
            {
                if (terrainList.GetTerrain(i).Value is not null)
                {
                    terrainList.SetTerrain(i, value: TerrainType);
                }
            }

            canPlaceHere = canPlaceHere && mapContainer.Map.CanChangeTerrain(this, hexX, hexY, hexLevel, terrain: terrainList);
        }

        return canPlaceHere;
    }

    // ILTer.pas:236
    public override bool PlaceHex(MapContainer mapContainer, int hexX, int hexY, int hexLevel)
    {
        bool result = base.PlaceHex(mapContainer, hexX, hexY, hexLevel);
        if (result)
        {
            result = false;
            TerrainType = GetValidTerrainType(mapContainer.GetMapLevel(hexLevel), hexX, hexY);
            if (TerrainType >= 0)
            {
                ApplyStoredTerrainImage();
                if (ImageIndex != -1)
                {
                    if (!EditMode)
                    {
                        OverrideTerrain();
                    }

                    return true;
                }
            }
        }

        return result;
    }

    // ILTer.pas:89
    public virtual bool ValidTerrainType(int terrainType)
    {
        if (terrainType >= 0)
        {
            int index = GetTerrainTypeImage(terrainType);
            ImageSequenceList sequences = Resource.ImageSequenceList;
            return sequences is null ? Resource.ImageLibrary.ImageExist(index) : sequences.GetImageSequence(index) is not null;
        }
        else
        {
            return false;
        }
    }

    // ILTer.pas:126
    public virtual int GetTerrainTypeImage(int terrainType) => terrainType;

    // A stored terrain below 0 is not an image row (docs/specs/deviations.md section 56). The image
    // already on the object stays.
    protected void ApplyStoredTerrainImage()
    {
        if (TerrainType >= 0)
        {
            ImageIndex = GetTerrainTypeImage(TerrainType);
        }
    }

    // ILTer.pas:84
    public virtual int ForceTerrainType(MapLevel mapLevel, int hexX, int hexY) => -2;

    // ILTer.pas:107
    public virtual int GetValidTerrainType(MapLevel mapLevel, int hexX, int hexY)
    {
        int result = GetMostFrequentMapFieldTerrainType(mapLevel, hexX, hexY, defaultValue: -1);
        if (!ValidTerrainType(result))
        {
            result = ForceTerrainType(mapLevel, hexX, hexY);
            if (EditMode || result != -2)
            {
                if (!ValidTerrainType(result))
                {
                    result = 0;
                    int count = Resource.Engine.GamePack.TerrainTypes.Count;
                    while (result < count && !ValidTerrainType(result))
                    {
                        result = (result + 1).TruncateToSByte();
                    }

                    if (result == count)
                    {
                        return -1;
                    }
                }
            }
        }

        return result;
    }

    public int ImageIndex { get; protected set; }
    public int TerrainType { get; protected set; } = -1;

    public virtual void RestoreTerrain(MapFieldVisit visit) { }

    // True for a ground effect that a caster laid and that still runs, so a later change of the ground
    // ends it early. Player 0, the independents, is a caster as well (deviations.md section 125).
    protected static bool EndsEarly(PlayerId? caster, int daysRemaining)
        => caster.NormalizeOptional() is { } player && daysRemaining > 0 && (player != PlayerId.Independent || !GateSwitches.EmulateOriginalBugs);
}
