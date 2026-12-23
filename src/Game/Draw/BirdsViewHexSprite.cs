#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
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
        if (StrategicMap.Current.ViewMapLevel == _layer)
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
                ImageDraw.Required(GamePack.Current.GeneralImages, index: 5).ShowBlended(imageX, imageY, lockedSurface, table: GraphicsState.AlphaBlendTable.LookupTables[intensity]);
            }

            PresentationRandom.Seed = StrategicMap.Current.InitialRandomSeed;
            for (int i = 0; i <= 200; i++)
            {
                int radius = PresentationRandom.Draw(448);
                int direction = PresentationRandom.Draw(360);
                int delay = PresentationRandom.Draw(30);
                if (_frame - delay >= 0)
                {
                    AbilityRules.PolarToCartesian(direction, radius, out int x, out int y);
                    _ = GamePack.Current.SpellControl[SpellId.Watcher].CastImages.Show(0, pixelX + x, pixelY + y, frame: _frame - delay, lockedSurface);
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
        _ = GamePack.Current.SpellControl[SpellId.BirdsView].CastSounds.Play(0);
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, x, y, radius: 0);
        MapLevel level = StrategicMap.Current.MapContainer.MapLevels[layer];
        while (walk.Radius <= radius)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height)
            {
                if (!level.GetField(walk.X, walk.Y).GetExplored(StrategicMap.Current.SeatedPlayer))
                {
                    _hexes.Add(walk.HexNumber);
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        _ = StrategicMap.Current.DynamicFixedVisibleHexSprite.AddChild(this);
    }

    // GlobalSpells.pas:444
    public void StopAnimation()
    {
        _ = StrategicMap.Current.DynamicFixedVisibleHexSprite.RemoveChild(this);
        _ = StrategicMap.Current.DynamicVisibleHexSprite.RemoveChild(this);
        Dispose();
    }
}
