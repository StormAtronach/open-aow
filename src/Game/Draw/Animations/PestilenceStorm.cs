// Translated from Storms.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.World;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Draw.Animations;

// poison cloud resource
public class PestilenceStorm(CustomNode? owner) : Storm(owner)
{
    public new const int ClassId = 135_745;

    // InitializeStorm sets it before the storm is on the map.
    private PoisonCloud.Resource _cloudResource = null!;

    // Storms.pas:644
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        int hexY = HexY;
        HexGeometry.HexToPixel(HexX, hexY, out int x, out int y);
        x = x - pixelXSurface + 8;
        y -= pixelYSurface;
        // The resource of a cloud has its images.
        ImageSequence? sequence = _cloudResource.ImageSequenceList!.GetImageSequence(0);
        while (sequence is not null)
        {
            int frame = sequence.GetUnloopedFrameIndex(FrameCounter);
            if (frame != -1 && ImageDraw.Optional(sequence.ImageLibrary, index: frame) is { } drawnImage)
            {
                int blend = sequence.TotalSequenceFrames;
                blend = blend != 0 ? FrameCounter * 100 / blend : 100;
                drawnImage.ShowBlended(x + sequence.OffsetX, y + sequence.OffsetY, lockedSurface, table: GraphicsState.ShadowBlendTable.LookupTables[blend]);
            }

            sequence = sequence.Next;
        }
    }

    // Storms.pas:725
    public override StormDamageInfo GetTargetDamageInfo(PlayerId? player, int x, int y, int mapLevel, StormDamageInfo info)
    {
        AbilityRules.RetrieveStormDamageInfo(player, storm: StormType.Pestilence, x, y, mapLevel, innerRadius: 0, outerRadius: 2, out info, engine: GetEngine());
        return info;
    }

    // Storms.pas:716
    public override void UpdateTargetSelection(TargetSelectionControl selection)
    {
        base.UpdateTargetSelection(selection);
        GameEngine engine = GetEngine();
        // { Original adds to the map selection without clearing its existing hexes. }
        for (int i = 0, last = HexGeometry.RadiusToHexNumber(3) - 1; i <= last; i++)
        {
            engine.StrategicMap.TargetSelection.HexNumbers.Add(0);
        }
    }

    // Storms.pas:668
    public override void InitializeStorm(PlayerId? player, int x, int y, int mapLevel)
    {
        Rect dimensions = default;
        GameEngine engine = GetEngine();
        // The game set has the resource of the poison cloud.
        _cloudResource = engine.GamePack.MapObjectResourceList.FindChild<PoisonCloud.Resource>(PoisonCloud.Resource.ClassId)!;
        base.InitializeStorm(player, x, y, mapLevel);
        dimensions.Left = -80;
        dimensions.Right = 96;
        dimensions.Top = -80;
        dimensions.Bottom = 96;
        SetDimensions(dimensions);
        StrategicMap strategicMap = engine.StrategicMap;
        _ = strategicMap.ValidateTerrainObservation(strategicMap.CurrentPlayer, x, y, L: mapLevel, radius: 2);
        StrategicMap engineStrategicMap = engine.StrategicMap;
        if (engineStrategicMap.CurrentPlayer == engineStrategicMap.SeatedPlayer || engineStrategicMap.TerrainVisible(x, y, L: mapLevel, radius: 2))
        {
            _ = engine.GamePack.SpellControl[SpellId.Pestilence].CastSounds.Play(0);
        }

        _ = PlaceHex(engine.StrategicMap.MapContainer, x, y, mapLevel);
    }

    // Storms.pas:690
    public override bool UpdateStorm()
    {
        NewFrame();
        // The resource of a cloud has its images.
        ImageSequence? sequence = _cloudResource.ImageSequenceList!.GetImageSequence(0);
        int frame = -1;
        while (sequence is not null && frame == -1)
        {
            frame = sequence.GetUnloopedFrameIndex(FrameCounter);
            sequence = sequence.Next;
        }
        if (frame == -1)
        {
            PoisonCloud cloud = _cloudResource.CreateResourceUser<PoisonCloud>();
            cloud.TurnsRemaining = 3;
            StrategicMap strategicMap = GetEngine().StrategicMap;
            cloud.Player = strategicMap.CurrentPlayer;
            int hexLevel = HexLevel;
            int hexY = HexY;
            int hexX = HexX;
            if (strategicMap.PlaceHex(cloud, hexX, hexY, L: hexLevel))
            {
                cloud.TriggerDamage();
            }
            else
            {
                cloud.Dispose();
            }

            return false;
        }
        else
        {
            return true;
        }
    }

    // Storms.pas:685
    public override void FinalizeStorm() => base.FinalizeStorm();

    // Storms.pas:639
    public override string Name() => AbilityRules.TranslateResourceString(GetEngine(), S: GameTables.PestilenceStormText);

}
