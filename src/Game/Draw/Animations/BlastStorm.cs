// Translated from Storms.pas.
using Aow.Engine.Nodes;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Draw.Animations;

// storm image library
public class BlastStorm(CustomNode? owner) : Storm(owner)
{
    private CustomImageLibrary? _stormImages;

    // Storms.pas:338
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        // The images are back between the end of the storm and its removal.
        if (_stormImages is null)
        {
            return;
        }

        int frame = FrameCounter % _stormImages.Count;
        int hexY = HexY;
        HexGeometry.HexToPixel(HexX, hexY, out int x, out int y);
        LibraryImage stormImage = ImageDraw.Required(_stormImages, index: frame);
        x = x - (stormImage.Width >>> 1) + 10;
        y = y - (stormImage.Height >>> 1) - 42;
        stormImage.Show(x - pixelXSurface, y - pixelYSurface, lockedSurface);
    }

    // Storms.pas:358
    public override StormDamageInfo GetTargetDamageInfo(PlayerId? player, int x, int y, int mapLevel, StormDamageInfo info)
    {
        AbilityRules.RetrieveStormDamageInfo(player, storm: StormType(), x, y, mapLevel, innerRadius: 0, outerRadius: 4, out info, engine: GetEngine());
        return info;
    }

    // Storms.pas:349
    public override void UpdateTargetSelection(TargetSelectionControl selection)
    {
        base.UpdateTargetSelection(selection);
        selection.HexNumbers.Clear();
        for (int i = 0, last = HexGeometry.RadiusToHexNumber(5) - 1; i <= last; i++)
        {
            selection.HexNumbers.Add(0);
        }
    }

    // Storms.pas:276
    public override void InitializeStorm(PlayerId? player, int x, int y, int mapLevel)
    {
        Rect dimensions = default;
        base.InitializeStorm(player, x, y, mapLevel);
        string stormFileName = StormFileName();
        GameEngine engine = GetEngine();
        _stormImages = engine.GamePack.ImageLibraryManager.LinkToImageLibrary(ImageLibraryManagerCategories.Disk, fileName: stormFileName);
        if (Visible)
        {
            // The game has the images of its storms.
            _stormImages!.LoadDiscardableImageData();
        }

        LibraryImage stormImage = ImageDraw.Required(_stormImages, index: 0);
        dimensions.Left = -(stormImage.Width >>> 1);
        dimensions.Right = stormImage.Width >>> 1;
        dimensions.Top = -(stormImage.Height >>> 1);
        dimensions.Bottom = stormImage.Height >>> 1;
        SetDimensions(dimensions);
        StrategicMap strategicMap = engine.StrategicMap;
        _ = strategicMap.ValidateTerrainObservation(strategicMap.CurrentPlayer, x, y, L: mapLevel, radius: 4);
        StrategicMap engineStrategicMap = engine.StrategicMap;
        if (engineStrategicMap.CurrentPlayer == engineStrategicMap.SeatedPlayer || engineStrategicMap.TerrainVisible(x, y, L: mapLevel, radius: 4))
        {
            _ = AudioPlayback.PlaySample("SFX\\ATTACK\\STORMBIG.WAV");
        }

        _ = PlaceHex(engine.StrategicMap.MapContainer, x, y, mapLevel);
    }

    // Storms.pas:312
    public override bool UpdateStorm()
    {
        GameEngine engine = GetEngine();
        NewFrame();
        if (FrameCounter == 8)
        {
            int hexLevel = HexLevel;
            int hexY = HexY;
            int hexX = HexX;
            _ = engine.StrategicMap.ChangeTerrain(null, hexX, hexY, L: hexLevel, radius: 1, changeTerrainProc: ChangeStormTerrain, terrainChangedProc: StormTerrainChanged);
        }
        else
        {
            if (FrameCounter == 12)
            {
                int hexLevel = HexLevel;
                int hexY = HexY;
                int hexX = HexX;
                _ = engine.StrategicMap.ChangeTerrain(null, hexX, hexY, L: hexLevel, radius: 2, changeTerrainProc: ChangeStormTerrain, terrainChangedProc: StormTerrainChanged);
            }
            else
            {
                if (FrameCounter == 18)
                {
                    int hexLevel = HexLevel;
                    int hexY = HexY;
                    int hexX = HexX;
                    _ = engine.StrategicMap.ChangeTerrain(null, hexX, hexY, L: hexLevel, radius: 3, changeTerrainProc: ChangeStormTerrain, terrainChangedProc: StormTerrainChanged);
                }
                else
                {
                    if (FrameCounter == 22)
                    {
                        int hexLevel = HexLevel;
                        int hexY = HexY;
                        int hexX = HexX;
                        _ = engine.StrategicMap.ChangeTerrain(null, hexX, hexY, L: hexLevel, radius: 4, changeTerrainProc: ChangeStormTerrain, terrainChangedProc: StormTerrainChanged);
                    }
                }
            }
        }
        // A storm has its images from its start to its end.
        if (_stormImages!.Count == FrameCounter)
        {
            AbilityRules.TriggerStormDamage(mapLevel: HexLevel, y: HexY, x: HexX, storm: StormType(), innerRadius: 0, outerRadius: 4, player: engine.StrategicMap.CurrentPlayer, engine: engine);
            return false;
        }
        else
        {
            return true;
        }
    }

    // Storms.pas:331
    public override void FinalizeStorm()
    {
        // A storm that failed at its start has no images yet.
        if (_stormImages is { } images)
        {
            _stormImages = null;
            images.ReleaseDiscardableImageData();
            string stormFileName = StormFileName();
            GetEngine().GamePack.ImageLibraryManager.ReleaseImageLibrary(ImageLibraryManagerCategories.Disk, fileName: stormFileName);
        }

        base.FinalizeStorm();
    }

    // Storms.pas:304
    public virtual void ChangeStormTerrain(MapField mapField, ref sbyte terrainType, in sbyte overlayType)
    {
    }

    // Storms.pas:308
    public virtual void StormTerrainChanged(MapField mapField, sbyte originalTerrainType, sbyte originalOverlayType)
    {
    }

    // Storms.pas:294
    public virtual string StormFileName() => "";

    // Storms.pas:299
    public virtual StormType StormType() => Magic.Spells.StormType.None;
}
