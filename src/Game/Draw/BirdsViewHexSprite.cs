// Translated from GlobalSpells.pas.
using Aow.Engine.Nodes;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
namespace Aow.Game.Draw;

// X/Y/layer unexplored hexagons, animation frame
public sealed class BirdsViewHexSprite(CustomNode? owner) : FixedVisibleHexSprite(owner)
{

    private int _x;
    private int _y;
    private int _layer;
    private readonly List<int> _hexes = [];
    private int _frame;

    // GlobalSpells.pas:412
    public override void Dispose() => base.Dispose();

    // GlobalSpells.pas:418
    public override int GetShowPriority() => 2_013_265_920;

    // GlobalSpells.pas:451
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        GameEngine engine = GetEngine();
        if (engine.StrategicMap.ViewMapLevel == _layer)
        {
            _frame += 1;
            int intensity = 100 - (_frame * 2);
            HexGeometry.HexToPixel(_x, _y, out int pixelX, out int pixelY);
            pixelX = pixelX - pixelXSurface - 8;
            pixelY -= pixelYSurface;
            int imageX = default;
            int imageY = default;
            for (int i = 0, last = _hexes.Count - 1; i <= last; i++)
            {
                HexGeometry.HexNumberToPixel(_hexes[i], ref imageX, ref imageY);
                imageX += pixelX;
                imageY += pixelY;
                ImageDraw.Required(engine.GamePack.GeneralImages, index: 5).ShowBlended(imageX, imageY, lockedSurface, table: GraphicsState.AlphaBlendTable.LookupTables[intensity]);
            }

            PresentationRandom.Seed = engine.StrategicMap.InitialRandomSeed;
            for (int i = 0; i <= 200; i++)
            {
                int radius = PresentationRandom.Draw(448);
                int direction = PresentationRandom.Draw(360);
                int delay = PresentationRandom.Draw(30);
                if (_frame - delay >= 0)
                {
                    AbilityRules.PolarToCartesian(direction, radius, out int x, out int y);
                    _ = engine.GamePack.SpellControl[SpellId.Watcher].CastImages.Show(0, pixelX + x, pixelY + y, frame: _frame - delay, lockedSurface);
                }
            }

            if (_frame == 50)
            {
                StopAnimation();
            }
        }
    }

    // GlobalSpells.pas:421
    public void StartAnimation(int x, int y, int layer, int radius)
    {
        _x = x;
        _y = y;
        _layer = layer;
        _frame = 0;
        GameEngine engine = GetEngine();
        _ = engine.GamePack.SpellControl[SpellId.BirdsView].CastSounds.Play(0);
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, x, y, radius: 0);
        StrategicMap strategicMap = engine.StrategicMap;
        MapLevel level = strategicMap.MapContainer.MapLevels[layer];
        while (walk.Radius <= radius)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height)
            {
                if (!level.GetField(walk.X, walk.Y).GetExplored(strategicMap.SeatedPlayer))
                {
                    _hexes.Add(walk.HexNumber);
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        _ = strategicMap.DynamicFixedVisibleHexSprite.AddChild(this);
    }

    // GlobalSpells.pas:444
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
