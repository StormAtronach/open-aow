// Translated from HSEngine.pas.
using Aow.Game.Draw;
using Aow.Graphics;

using Aow.Rtl;

namespace Aow.Game.World.Map;

// shows a map on a surface. FStaticSurface (the static scene, kept between frames),
// _sceneWidth, _sceneHeight, _sceneX, _sceneY, _sceneL, _staticSurfaceValid, OnSceneChanged
// (published), FHSMap. SetHSMap points the map's OnCenterView, OnChangeView and OnViewLevel at
// CenterScene, ChangeScene and SetSceneL
public sealed class HexSpriteMapViewer : Component
{
    private int _sceneWidth;
    private int _sceneHeight;
    private int _sceneX;
    private int _sceneY;
    private int _sceneL;

    [Published]
    public event EventHandler? SceneChanged;
    private GameMap? _hexSpriteMap;

    // Port extension: the scene drawn under the original clamp before ShowCenteredMap centers it.
    internal Surface? CenteredSurface { get; private set; }

    // HSEngine.pas:4670
    public HexSpriteMapViewer(Component? owner) : base(owner)
    {
        StaticSurfaceValid = false;
        SceneChanged = null;
    }

    // HSEngine.pas:4678
    // { Leaves the map's OnChangeView set (original slip). }
    public override void Dispose()
    {
        if (_hexSpriteMap is not null)
        {
            _hexSpriteMap.SetCenterViewHandler(null);
            _hexSpriteMap.SetViewLevelHandler(null);
        }
        CenteredSurface?.Dispose();
        base.Dispose();
    }

    // HSEngine.pas:4718
    public void SetHexSpriteMap(GameMap? hexSpriteMap)
    {
        _hexSpriteMap = hexSpriteMap;
        if (_hexSpriteMap is not null)
        {
            // { Install viewer callbacks on the assigned map. }
            _hexSpriteMap.SetCenterViewHandler(CenterScene);
            _hexSpriteMap.SetChangeViewHandler(ChangeScene);
            _hexSpriteMap.SetViewLevelHandler(SetSceneL);
        }
    }

    // HSEngine.pas:4794
    public void VerifyStaticSurface(Surface surface)
    {
        if (StaticSurface is not null && StaticSurface.GetPixelFormatId() != surface.GetPixelFormatId())
        {
            StaticSurface = null;
        }

        if (StaticSurface is null || StaticSurface.Width != _sceneWidth || StaticSurface.Height != _sceneHeight)
        {
            if (StaticSurface is null)
            {
                PixelFormat pixelFormatId = surface.GetPixelFormatId();
                StaticSurface = new DataSurface(_sceneWidth, _sceneHeight, pixelFormatId, palette: null);
            }
            else
            {
                _ = StaticSurface.Resize(_sceneWidth, _sceneHeight);
            }

            // ShowScene draws only with a map.
            _hexSpriteMap!.StaticSceneInvalid = true;
            StaticSurfaceValid = false;
        }
    }

    // HSEngine.pas:4689
    public void ChangeScene(int pixelX, int pixelY, int mapLevel)
    {
        if (_hexSpriteMap is not null)
        {
            SetSceneX(pixelX);
            SetSceneY(pixelY);
            SetSceneL(mapLevel);
            if (_hexSpriteMap.SetViewPort(_sceneX, _sceneY, mapLevel: _sceneL, _sceneWidth, _sceneHeight) && SceneChanged is not null)
            {
                SceneChanged(this, EventArgs.Empty);
            }
        }
    }

    // HSEngine.pas:4702
    public void CenterScene(int hexX, int hexY, int hexLevel)
    {
        if (_hexSpriteMap is not null)
        {
            HexGeometry.HexToPixel(hexX, hexY, out int pixelX, out int pixelY);
            SetSceneX(pixelX + 16 - (_sceneWidth >>> 1));
            SetSceneY(pixelY + 16 - (_sceneHeight >>> 1));
            SetSceneL(hexLevel);
            if (_hexSpriteMap.SetViewPort(_sceneX, _sceneY, mapLevel: _sceneL, _sceneWidth, _sceneHeight) && SceneChanged is not null)
            {
                SceneChanged(this, EventArgs.Empty);
            }
        }
    }

    // HSEngine.pas:4730
    public void SetSceneL(int mapLevel)
    {
        if (_hexSpriteMap is not null)
        {
            if (mapLevel < 0)
            {
                mapLevel = 0;
            }

            if (mapLevel >= _hexSpriteMap.MapContainer.LevelCount)
            {
                mapLevel = _hexSpriteMap.MapContainer.LevelCount - 1;
            }

            _sceneL = mapLevel;
        }
    }

    // HSEngine.pas:4742
    public void SetSceneX(int sceneX)
    {
        if (_hexSpriteMap is not null)
        {
            if (sceneX < 16)
            {
                sceneX = 16;
            }

            _sceneX = _hexSpriteMap.MaxPixelX < _sceneWidth + sceneX + 16 ? _hexSpriteMap.MaxPixelX - _sceneWidth - 16 : sceneX;
        }
    }

    // HSEngine.pas:4756
    public void SetSceneY(int sceneY)
    {
        if (_hexSpriteMap is not null)
        {
            if (sceneY < 16)
            {
                sceneY = 16;
            }

            _sceneY = _hexSpriteMap.MaxPixelY - 16 < _sceneHeight + sceneY ? _hexSpriteMap.MaxPixelY - _sceneHeight - 16 : sceneY;
        }
    }

    // HSEngine.pas:4770
    public void SetSceneWidth(int width)
    {
        GameMap? map = _hexSpriteMap;
        if (map is not null && width > 0)
        {
            _sceneWidth = width;
            SetSceneX(_sceneX);
        }
    }

    // HSEngine.pas:4782
    public void SetSceneHeight(int height)
    {
        GameMap? map = _hexSpriteMap;
        if (map is not null && height > 0)
        {
            _sceneHeight = height;
            SetSceneY(_sceneY);
        }
    }

    // HSEngine.pas:4837
    public void ResetStaticSurface() => StaticSurface = null;

    // HSEngine.pas:4843
    public void ShowScene(int surfaceX, int surfaceY, Surface surface)
    {
        Rect sceneRectangle = default;
        Surface target = surface;
        int targetX = surfaceX;
        int targetY = surfaceY;
        try
        {
            object? storedMap = _hexSpriteMap;
            if (storedMap is not null)
            {
                // The field holds the map. The object-typed copy belongs to #150.
                GameMap map = (GameMap)storedMap;
                if (map.SetViewPort(_sceneX, _sceneY, mapLevel: _sceneL, _sceneWidth, _sceneHeight) && SceneChanged is not null)
                {
                    SceneChanged(this, EventArgs.Empty);
                }

                // Port extension: a scene larger than the map draws as the original does into
                // FCenteredSurface, then ShowCenteredMap centers the map on Target and fills the rest black.
                if (SceneExceedsMap)
                {
                    surface = VerifyCenteredSurface(target);
                    surfaceX = 0;
                    surfaceY = 0;
                }
                else
                {
                    CenteredSurface?.Dispose();
                    CenteredSurface = null;
                }

                VerifyStaticSurface(surface);
                sceneRectangle.Left = surfaceX;
                sceneRectangle.Right = _sceneWidth + surfaceX;
                sceneRectangle.Top = surfaceY;
                sceneRectangle.Bottom = _sceneHeight + surfaceY;
                LockedSurface lockedSurface = default;
                if (map.StaticSceneInvalid)
                {
                    map.UpdateStaticScene();
                    map.UpdateDynamicScene();
                    if (surface.Lock(ref lockedSurface, rectangle: sceneRectangle) >= 0)
                    {
                        map.DrawStaticScene(in lockedSurface);
                        map.DrawDynamicScene(ref lockedSurface);
                        _ = surface.Unlock(lockedSurface);
                    }

                    StaticSurfaceValid = false;
                }
                else
                {
                    if (StaticSurfaceValid)
                    {
                        // VerifyStaticSurface above made the surface.
                        _ = StaticSurface!.BlitClipped(surface, surfaceX, surfaceY);
                        map.UpdateDynamicScene();
                        if (surface.Lock(ref lockedSurface, rectangle: sceneRectangle) >= 0)
                        {
                            map.DrawDynamicScene(ref lockedSurface);
                            _ = surface.Unlock(lockedSurface);
                        }
                    }
                    else
                    {
                        map.UpdateStaticScene();
                        // VerifyStaticSurface above made the surface.
                        if (StaticSurface!.Lock(ref lockedSurface) >= 0)
                        {
                            map.DrawStaticScene(in lockedSurface);
                            _ = StaticSurface.Unlock();
                            StaticSurfaceValid = true;
                        }

                        if (StaticSurface.BlitClipped(surface, surfaceX, surfaceY) >= 0)
                        {
                            map.UpdateDynamicScene();
                            if (surface.Lock(ref lockedSurface, rectangle: sceneRectangle) >= 0)
                            {
                                map.DrawDynamicScene(ref lockedSurface);
                                _ = surface.Unlock(lockedSurface);
                            }
                        }
                    }
                }

                if (surface != target)
                {
                    ShowCenteredMap(target, targetX, targetY);
                }
            }
        }
        catch (Exception error)
        {
            if (!DrawFault.Record(error, itemKind: nameof(HexSpriteMapViewer)))
            {
                throw;
            }
        }
    }

    // Port extension: the original never showed a scene wider or taller than the map. SceneX and
    // SceneY keep the original clamp there, so the view port and the saved view stay the original's.
    public bool SceneExceedsMap => _hexSpriteMap is not null && (_sceneWidth > _hexSpriteMap.MaxPixelX - 32 || _sceneHeight > _hexSpriteMap.MaxPixelY - 32);

    // Port extension: the part of the scene that shows the map under the original clamp. On an axis
    // where the scene fits inside the map it spans the scene.
    public Rect GetMapSceneRectangle()
    {
        Rect rectangle = default;
        if (_hexSpriteMap is not null)
        {
            rectangle.Left = Math.Max(16 - _sceneX, 0);
            rectangle.Top = Math.Max(16 - _sceneY, 0);
            rectangle.Right = Math.Min(_hexSpriteMap.MaxPixelX - 16 - _sceneX, _sceneWidth);
            rectangle.Bottom = Math.Min(_hexSpriteMap.MaxPixelY - 16 - _sceneY, _sceneHeight);
        }

        return rectangle;
    }

    // Port extension: where ShowScene shows the map, centered in the scene. It equals
    // GetMapSceneRect when the scene fits inside the map.
    public Rect GetMapDisplayRectangle()
    {
        Rect rectangle = GetMapSceneRectangle();
        int width = rectangle.Right - rectangle.Left;
        int height = rectangle.Bottom - rectangle.Top;
        rectangle.Left = (_sceneWidth - width) >> 1;
        rectangle.Top = (_sceneHeight - height) >> 1;
        rectangle.Right = rectangle.Left + width;
        rectangle.Bottom = rectangle.Top + height;
        return rectangle;
    }

    // Port extension: turns a point of the shown scene into the scene point of the original clamp,
    // which the map mouse takes. A point outside the centered map gives false.
    public bool SceneToMapMouse(ref int sceneX, ref int sceneY)
    {
        if (!SceneExceedsMap)
        {
            return true;
        }

        Rect shown = GetMapDisplayRectangle();
        if (sceneX < shown.Left || sceneX >= shown.Right || sceneY < shown.Top || sceneY >= shown.Bottom)
        {
            return false;
        }

        Rect source = GetMapSceneRectangle();
        sceneX += source.Left - shown.Left;
        sceneY += source.Top - shown.Top;
        return true;
    }

    // Port extension: the scene-sized surface that ShowScene draws on when the scene exceeds the map.
    public Surface VerifyCenteredSurface(Surface surface)
    {
        if (CenteredSurface is not null && CenteredSurface.GetPixelFormatId() != surface.GetPixelFormatId())
        {
            CenteredSurface.Dispose();
            CenteredSurface = null;
        }

        if (CenteredSurface is null)
        {
            CenteredSurface = new DataSurface(_sceneWidth, _sceneHeight, pixelFormatId: surface.GetPixelFormatId(), palette: null);
        }
        else if (CenteredSurface.Width != _sceneWidth || CenteredSurface.Height != _sceneHeight)
        {
            _ = CenteredSurface.Resize(_sceneWidth, _sceneHeight);
        }

        return CenteredSurface;
    }

    // Port extension: fills the scene outside the centered map black and copies the map part of
    // FCenteredSurface into the centered rectangle.
    public void ShowCenteredMap(Surface target, int surfaceX, int surfaceY)
    {
        LockedSurface lockedSurface = default;
        Rect source = GetMapSceneRectangle();
        Rect shown = GetMapDisplayRectangle();
        if (target.Lock(ref lockedSurface, rectangle: new Rect(surfaceX, surfaceY, surfaceX + _sceneWidth, surfaceY + _sceneHeight)) >= 0)
        {
            FillOutsideRectangle(shown, lockedSurface);
            _ = target.Unlock(lockedSurface);
        }

        // ShowScene drew on the centered surface before this step.
        _ = CenteredSurface!.BlitClipped(target, sourceRectangle: source, surfaceX + shown.Left, surfaceY + shown.Top);
    }

    // Port extension: fills every pixel of SD outside Inside black.
    public static void FillOutsideRectangle(Rect inside, in LockedSurface lockedSurface)
    {
        _ = PixelFormats.ColorFillSurfaceDescription(new Rect(0, 0, lockedSurface.Width, inside.Top), color: Color.Black, lockedSurface);
        _ = PixelFormats.ColorFillSurfaceDescription(new Rect(0, inside.Bottom, lockedSurface.Width, lockedSurface.Height), color: Color.Black, lockedSurface);
        _ = PixelFormats.ColorFillSurfaceDescription(new Rect(0, inside.Top, inside.Left, inside.Bottom), color: Color.Black, lockedSurface);
        _ = PixelFormats.ColorFillSurfaceDescription(new Rect(inside.Right, inside.Top, lockedSurface.Width, inside.Bottom), color: Color.Black, lockedSurface);
    }

    public GameMap? HexSpriteMap { get => _hexSpriteMap; set => SetHexSpriteMap(value); }
    public Surface? StaticSurface { get; private set; }
    public bool StaticSurfaceValid { get; private set; }
    public int SceneX { get => _sceneX; set => SetSceneX(value); }
    public int SceneY { get => _sceneY; set => SetSceneY(value); }
    public int SceneL { get => _sceneL; set => SetSceneL(value); }
    public int SceneWidth { get => _sceneWidth; set => SetSceneWidth(value); }
    public int SceneHeight { get => _sceneHeight; set => SetSceneHeight(value); }
}
