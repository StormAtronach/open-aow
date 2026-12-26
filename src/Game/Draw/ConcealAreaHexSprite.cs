// Translated from GlobalSpells.pas.
using Aow.Engine.Nodes;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
namespace Aow.Game.Draw;

// X/Y/layer explored hexagons, animation frame
public sealed class ConcealAreaHexSprite(CustomNode? owner) : FixedVisibleHexSprite(owner)
{

    private int _x;
    private int _y;
    private int _layer;
    private readonly List<int> _hexes = [];
    private int _frame;

    // GlobalSpells.pas:205
    public override void Dispose() => base.Dispose();

    // GlobalSpells.pas:211
    public override int GetShowPriority() => 2_013_265_920;

    // GlobalSpells.pas:244
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        GameEngine engine = GetEngine();
        StrategicMap strategicMap = engine.StrategicMap;
        if (strategicMap.ViewMapLevel == _layer)
        {
            _frame += 1;
            int pixelX = default;
            int pixelY = default;
            if (engine.AnimationDetail == 2 && strategicMap.ViewMapLevel == _layer)
            {
                int intensity = 60 - Math.Abs((_frame * 3) - 60);
                HexGeometry.HexToPixel(_x, _y, out pixelX, out pixelY);
                pixelX = pixelX - pixelXSurface - 8;
                pixelY -= pixelYSurface;
                int imageX = default;
                int imageY = default;
                for (int i = _hexes.Count - 1; i >= 0; i--)
                {
                    HexGeometry.HexNumberToPixel(_hexes[i], ref imageX, ref imageY);
                    imageX += pixelX;
                    imageY += pixelY;
                    ImageDraw.Required(engine.GamePack.GeneralImages, index: 5).ShowBlended(imageX, imageY, lockedSurface, table: GraphicsState.AlphaBlendTable.LookupTables[intensity]);
                }
            }

            // { Original bug: Xhp/Yhp are uninitialized outside high detail. }
            PresentationRandom.Seed = engine.StrategicMap.InitialRandomSeed;
            for (int i = 0; i <= 200; i++)
            {
                int radius = PresentationRandom.Draw(448);
                int direction = PresentationRandom.Draw(360);
                int delay = PresentationRandom.Draw(20);
                if (_frame - delay >= 0)
                {
                    AbilityRules.PolarToCartesian(direction, radius, out int x, out int y);
                    _ = engine.GamePack.SpellControl[SpellId.Watcher].CastImages.Show(0, pixelX + x, pixelY + y, frame: _frame - delay, lockedSurface);
                }
            }

            if (_frame == 40)
            {
                StopAnimation();
            }
        }
    }

    // GlobalSpells.pas:214
    public void StartAnimation(int x, int y, int layer, int radius)
    {
        _x = x;
        _y = y;
        _layer = layer;
        _frame = 0;
        GameEngine engine = GetEngine();
        _ = engine.GamePack.SpellControl[SpellId.ConcealArea].CastSounds.Play(0);
        StrategicMap strategicMap = engine.StrategicMap;
        _ = strategicMap.DynamicFixedVisibleHexSprite.AddChild(this);
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, _x, _y, radius: 0);
        MapLevel level = strategicMap.MapContainer.MapLevels[_layer];
        while (walk.Radius <= radius)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height)
            {
                if (level.GetField(walk.X, walk.Y).GetExplored(strategicMap.SeatedPlayer))
                {
                    _hexes.Add(walk.HexNumber);
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }
    }

    // GlobalSpells.pas:237
    public void StopAnimation()
    {
        // The map can be gone before the animation stops.
        if (FindEngine()?.StrategicMapOrNull is { } strategicMap)
        {
            _ = strategicMap.DynamicFixedVisibleHexSprite.RemoveChild(this);
            _ = strategicMap.DynamicVisibleHexSprite.RemoveChild(this);
        }

        Dispose();
    }
}
