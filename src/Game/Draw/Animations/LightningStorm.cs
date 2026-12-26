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
public class LightningStorm(CustomNode? owner) : Storm(owner)
{
    public new const int ClassId = 135_739;

    private CustomImageLibrary? _stormImages;

    // Storms.pas:429
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        // The images are back between the end of the storm and its removal.
        if (_stormImages is null)
        {
            return;
        }

        int frame = FrameCounter % _stormImages.Count;
        if (ImageDraw.OptionalSlot(_stormImages, index: frame) is { } stormImage)
        {
            int hexY = HexY;
            HexGeometry.HexToPixel(HexX, hexY, out int x, out int y);
            x = x - (stormImage.Width >>> 1) + 20;
            y = y - stormImage.Height + 32 + 40;
            stormImage.Show(x - pixelXSurface, y - pixelYSurface, lockedSurface);
        }
    }

    // Storms.pas:487
    public override StormDamageInfo GetTargetDamageInfo(PlayerId? player, int x, int y, int mapLevel, StormDamageInfo info)
    {
        AbilityRules.RetrieveStormDamageInfo(player, storm: StormType.Lightning, x, y, mapLevel, innerRadius: 0, outerRadius: 1, out info, engine: GetEngine());
        return info;
    }

    // Storms.pas:478
    public override void UpdateTargetSelection(TargetSelectionControl selection)
    {
        base.UpdateTargetSelection(selection);
        GameEngine engine = GetEngine();
        // { Original adds to the map selection, without clearing its existing hexes. }
        for (int i = 0, last = HexGeometry.RadiusToHexNumber(2) - 1; i <= last; i++)
        {
            engine.StrategicMap.TargetSelection.HexNumbers.Add(0);
        }
    }

    // Storms.pas:443
    public override void InitializeStorm(PlayerId? player, int x, int y, int mapLevel)
    {
        Rect dimensions = default;
        base.InitializeStorm(player, x, y, mapLevel);
        GameEngine engine = GetEngine();
        _stormImages = engine.GamePack.ImageLibraryManager.LinkToImageLibrary(ImageLibraryManagerCategories.Disk, fileName: "EFFECTS\\LIGHTN.ILB");
        if (Visible)
        {
            // The game has the images of its storms.
            _stormImages!.LoadDiscardableImageData();
        }

        LibraryImage stormImage = ImageDraw.Required(_stormImages, index: 0);
        dimensions.Left = -(stormImage.Width >>> 1);
        dimensions.Right = stormImage.Width >>> 1;
        dimensions.Top = -stormImage.Height + 32;
        dimensions.Bottom = 32;
        SetDimensions(dimensions);
        StrategicMap strategicMap = engine.StrategicMap;
        _ = strategicMap.ValidateTerrainObservation(strategicMap.CurrentPlayer, x, y, L: mapLevel, radius: 2);
        _ = PlaceHex(engine.StrategicMap.MapContainer, x, y, mapLevel);
    }

    // Storms.pas:466
    public override bool UpdateStorm()
    {
        NewFrame();
        // A storm has its images from its start to its end.
        if (_stormImages!.GetSafe(FrameCounter) is not null)
        {
            _ = AudioPlayback.PlaySample("SFX\\ATTACK\\LIGHTNG.WAV");
        }
        if (_stormImages.Count == FrameCounter)
        {
            GameEngine engine = GetEngine()!;
            AbilityRules.TriggerStormDamage(mapLevel: HexLevel, y: HexY, storm: StormType.Lightning, x: HexX, innerRadius: 0, outerRadius: 1, player: engine.StrategicMap.CurrentPlayer, engine: engine);
            return false;
        }
        else
        {
            return true;
        }
    }

    // Storms.pas:459
    public override void FinalizeStorm()
    {
        // A storm that failed at its start has no images yet.
        if (_stormImages is { } images)
        {
            _stormImages = null;
            images.ReleaseDiscardableImageData();
            GetEngine().GamePack.ImageLibraryManager.ReleaseImageLibrary(ImageLibraryManagerCategories.Disk, fileName: "EFFECTS\\LIGHTN.ILB");
        }

        base.FinalizeStorm();
    }

    // Storms.pas:424
    public override string Name() => AbilityRules.TranslateResourceString(GetEngine(), S: GameTables.LightningStormText);

}
