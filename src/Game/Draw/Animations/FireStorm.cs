#nullable disable warnings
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

public class FireStorm(CustomNode? owner) : Storm(owner)
{

    // Storms.pas:517
    public new const int ClassId = 135_742;

    // Storms.pas:527
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        int hexY = HexY;
        HexGeometry.HexToPixel(HexX, hexY, out int x, out int y);
        x = x - pixelXSurface + 8;
        y -= pixelYSurface;
        ImageSequence? sequence = GetEngine().GamePack.ImageSequences.ImageSequences[0];
        while (sequence is not null)
        {
            int frame = sequence.GetUnloopedFrameIndex(FrameCounter);
            if (frame != -1 && ImageDraw.Optional(sequence.ImageLibrary, index: frame) is { } drawnImage)
            {
                drawnImage.Show(x + sequence.OffsetX, y + sequence.OffsetY, lockedSurface);
            }

            sequence = sequence.Next;
        }
    }

    // Storms.pas:603
    public override StormDamageInfo GetTargetDamageInfo(PlayerId? player, int x, int y, int mapLevel, StormDamageInfo info)
    {
        AbilityRules.RetrieveStormDamageInfo(player, storm: StormType.Fire, x, y, mapLevel, innerRadius: 0, outerRadius: 2, out info, engine: GetEngine()!);
        return info;
    }

    // Storms.pas:594
    public override void UpdateTargetSelection(TargetSelectionControl selection)
    {
        base.UpdateTargetSelection(selection);
        GameEngine engine = GetEngine();
        // { Original adds to the map selection, without clearing its existing hexes. }
        for (int i = 0, last = HexGeometry.RadiusToHexNumber(3) - 1; i <= last; i++)
        {
            engine.StrategicMap.TargetSelection.HexNumbers.Add(0);
        }
    }

    // Storms.pas:545
    public override void InitializeStorm(PlayerId? player, int x, int y, int mapLevel)
    {
        Rect dimensions = default;
        base.InitializeStorm(player, x, y, mapLevel);
        dimensions.Left = -80;
        dimensions.Right = 96;
        dimensions.Top = -80;
        dimensions.Bottom = 96;
        SetDimensions(dimensions);
        GameEngine engine = GetEngine();
        StrategicMap strategicMap = engine.StrategicMap;
        _ = strategicMap.ValidateTerrainObservation(strategicMap.CurrentPlayer, x, y, L: mapLevel, radius: 2);
        _ = PlaceHex(engine.StrategicMap.MapContainer, x, y, mapLevel);
    }

    // Storms.pas:569
    public override bool UpdateStorm()
    {
        GameEngine engine = GetEngine();
        NewFrame();
        if (FrameCounter == 20)
        {
            AbilityRules.TriggerStormDamage(mapLevel: HexLevel, y: HexY, storm: StormType.Fire, x: HexX, innerRadius: 0, outerRadius: 2, player: engine.StrategicMap.CurrentPlayer, engine: engine);
            int hexLevel = HexLevel;
            int hexY = HexY;
            int hexX = HexX;
            _ = engine.StrategicMap.ChangeTerrain(this, hexX, hexY, L: hexLevel, radius: 2, changeTerrainProc: ChangeStormTerrain, terrainChangedProc: null);
        }

        ImageSequence? sequence = engine.GamePack.ImageSequences.ImageSequences[0];
        int frame = -1;
        while (sequence is not null && frame == -1)
        {
            frame = sequence.GetUnloopedFrameIndex(FrameCounter);
            sequence = sequence.Next;
        }

        if (frame == 1)
        {
            StrategicMap strategicMap = engine.StrategicMap;
            bool isVisible = strategicMap.CurrentPlayer == strategicMap.SeatedPlayer;
            if (!isVisible)
            {
                int hexLevel = HexLevel;
                int hexY = HexY;
                int hexX = HexX;
                isVisible = strategicMap.TerrainVisible(hexX, hexY, L: hexLevel, radius: 2);
            }

            if (isVisible)
            {
                // The sample is presentation: it comes from the sound generator (issue 417).
                int random = SoundRandom.Pick(2);
                _ = AudioPlayback.PlaySample(AbilityRules.ExplosionSfx[random]);
            }
        }

        return frame != -1;
    }

    // Storms.pas:559
    public override void FinalizeStorm() => base.FinalizeStorm();

    // Storms.pas:564
    public void ChangeStormTerrain(MapField mapField, ref sbyte terrainType, in sbyte overlayType)
    {
        if (terrainType == 6)
        {
            terrainType = 0;
        }
    }

    // Storms.pas:522
    public override string Name() => AbilityRules.TranslateResourceString(GetEngine(), S: GameTables.FireStormText);

}
