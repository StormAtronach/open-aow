#nullable disable warnings
// Translated from HSEngine.pas.
using Aow.Game.Draw;
using Aow.Graphics;

using Aow.Rtl;
using static Aow.Rtl.LegacyApplication;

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
    public void SetHexSpriteMap(GameMap? value)
    {
        _hexSpriteMap = value;
        if (_hexSpriteMap is not null)
        {
            // { Install viewer callbacks on the assigned map. }
            _hexSpriteMap.SetCenterViewHandler(CenterScene);
            _hexSpriteMap.SetChangeViewHandler(ChangeScene);
            _hexSpriteMap.SetViewLevelHandler(SetSceneL);
        }
    }

    // HSEngine.pas:4794
    public void VerifyStaticSurface(Surface? surface)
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

            _hexSpriteMap.StaticSceneInvalid = true;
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
    public void SetSceneL(int value)
    {
        if (_hexSpriteMap is not null)
        {
            if (value < 0)
            {
                value = 0;
            }

            if (value >= _hexSpriteMap.MapContainer.LevelCount)
            {
                value = _hexSpriteMap.MapContainer.LevelCount - 1;
            }

            _sceneL = value;
        }
    }

    // HSEngine.pas:4742
    public void SetSceneX(int value)
    {
        if (_hexSpriteMap is not null)
        {
            if (value < 16)
            {
                value = 16;
            }

            _sceneX = _hexSpriteMap.MaxPixelX < _sceneWidth + value + 16 ? _hexSpriteMap.MaxPixelX - _sceneWidth - 16 : value;
        }
    }

    // HSEngine.pas:4756
    public void SetSceneY(int value)
    {
        if (_hexSpriteMap is not null)
        {
            if (value < 16)
            {
                value = 16;
            }

            _sceneY = _hexSpriteMap.MaxPixelY - 16 < _sceneHeight + value ? _hexSpriteMap.MaxPixelY - _sceneHeight - 16 : value;
        }
    }

    // HSEngine.pas:4770
    public void SetSceneWidth(int value)
    {
        GameMap? m = _hexSpriteMap;
        if (m is not null && value > 0)
        {
            _sceneWidth = value;
            SetSceneX(_sceneX);
        }
    }

    // HSEngine.pas:4782
    public void SetSceneHeight(int value)
    {
        GameMap? m = _hexSpriteMap;
        if (m is not null && value > 0)
        {
            _sceneHeight = value;
            SetSceneY(_sceneY);
        }
    }

    // HSEngine.pas:4837
    public void ResetStaticSurface() => StaticSurface = null;

    private DataSurface? _layerSurface;
    private int _layerX;
    private int _layerY;
    private int _layerL = -1;

    // Pan experiment: on a logic tick the whole map scene (static and dynamic) is drawn into a layer
    // larger than the view by a margin. Between ticks no map drawing code runs, the layer is blitted
    // at the current view. The map's view port and visible lists end on the scene, as in the original.
    private void ShowLayeredScene(GameMap m, Surface surface, int X, int Y)
    {
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        int margin = PanExperiment.LayerMargin;
        int layerWidth = _sceneWidth + (2 * margin);
        int layerHeight = _sceneHeight + (2 * margin);
        PixelFormat format = surface.GetPixelFormatId();
        bool usable = _layerSurface is not null && _layerSurface.Width == layerWidth && _layerSurface.Height == layerHeight
            && _layerSurface.GetPixelFormatId() == format && _layerL == _sceneL;
        bool inside = usable && _sceneX >= _layerX && _sceneY >= _layerY && _sceneX + _sceneWidth <= _layerX + layerWidth && _sceneY + _sceneHeight <= _layerY + layerHeight;
        if (PanExperiment.LogicTick || !inside)
        {
            if (_layerSurface is null || _layerSurface.GetPixelFormatId() != format)
            {
                _layerSurface?.Dispose();
                _layerSurface = new DataSurface(layerWidth, layerHeight, pixelFormatId: format, palette: null);
            }
            else if (_layerSurface.Width != layerWidth || _layerSurface.Height != layerHeight)
            {
                _ = _layerSurface.Resize(layerWidth, layerHeight);
            }

            _layerX = _sceneX - margin;
            _layerY = _sceneY - margin;
            _layerL = _sceneL;
            _ = m.SetViewPort(_layerX, _layerY, mapLevel: _layerL, layerWidth, layerHeight);
            m.UpdateStaticScene();
            m.UpdateDynamicScene();
            LockedSurface locked = default;
            if (_layerSurface.Lock(ref locked) >= 0)
            {
                _ = PixelFormats.ColorFillSurfaceDescription(new Rect(0, 0, locked.Width, locked.Height), color: Color.Black, lockedSurface: locked);
                m.DrawStaticScene(in locked);
                m.DrawDynamicScene(ref locked);
                _ = _layerSurface.Unlock();
            }

            if (!PanExperiment.LogicTick)
            {
                PanExperiment.LayerMisses++;
            }
        }

        // The view port and the visible lists of the scene, for the mouse and the game, no drawing.
        _ = m.SetViewPort(_sceneX, _sceneY, mapLevel: _sceneL, _sceneWidth, _sceneHeight);
        m.UpdateStaticScene();
        m.UpdateDynamicScene();
        Rect source = new(_sceneX - _layerX, _sceneY - _layerY, _sceneX - _layerX + _sceneWidth, _sceneY - _layerY + _sceneHeight);
        _ = _layerSurface.BlitClipped(surface, sourceRectangle: source, X, Y);
        PanExperiment.ShowSceneMilliseconds += System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    }

    private DataSurface? _cacheSurface;
    private DataSurface? _verifySurface;
    private int _cacheX;
    private int _cacheY;
    private int _cacheL = -1;
    private int _cacheVersion = -1;

    // Pan experiment: the static scene comes from a cache larger than the view by a margin on
    // every side. A view inside the cache only moves the source rectangle of the blit.
    private void ShowCachedScene(GameMap m, Surface surface, int X, int Y)
    {
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        int margin = PanExperiment.CacheMargin;
        int cacheWidth = _sceneWidth + (2 * margin);
        int cacheHeight = _sceneHeight + (2 * margin);
        PixelFormat format = surface.GetPixelFormatId();
        bool inside = _cacheSurface is not null && _cacheSurface.Width == cacheWidth && _cacheSurface.Height == cacheHeight
            && _cacheSurface.GetPixelFormatId() == format && _cacheVersion == m.StaticVersion && _cacheL == _sceneL
            && _sceneX >= _cacheX && _sceneY >= _cacheY && _sceneX + _sceneWidth <= _cacheX + cacheWidth && _sceneY + _sceneHeight <= _cacheY + cacheHeight;
        if (!inside)
        {
            if (_cacheSurface is null || _cacheSurface.GetPixelFormatId() != format)
            {
                _cacheSurface?.Dispose();
                _cacheSurface = new DataSurface(cacheWidth, cacheHeight, pixelFormatId: format, palette: null);
            }
            else if (_cacheSurface.Width != cacheWidth || _cacheSurface.Height != cacheHeight)
            {
                _ = _cacheSurface.Resize(cacheWidth, cacheHeight);
            }

            _cacheX = _sceneX - margin;
            _cacheY = _sceneY - margin;
            _cacheL = _sceneL;
            BuildCacheList(m, draw: true);
            PanExperiment.CacheRedraws++;
        }

        Rect source = new(_sceneX - _cacheX, _sceneY - _cacheY, _sceneX - _cacheX + _sceneWidth, _sceneY - _cacheY + _sceneHeight);
        _ = _cacheSurface.BlitClipped(surface, sourceRectangle: source, X, Y);
        if (PanExperiment.Verify)
        {
            VerifyCachedStatic(m, surface, X, Y);
        }

        Rect r = new(X, Y, X + _sceneWidth, Y + _sceneHeight);
        m.UpdateDynamicScene();
        LockedSurface lockedSurface = default;
        if (surface.Lock(ref lockedSurface, r) >= 0)
        {
            m.DrawDynamicScene(ref lockedSurface);
            _ = surface.Unlock(lockedSurface);
        }

        PanExperiment.ShowSceneMilliseconds += System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    }

    // Pan experiment: the static list of the cached region, drawn into the cache while the view
    // port is on the region, then the view port goes back on the scene.
    private void BuildCacheList(GameMap m, bool draw)
    {
        _ = m.SetViewPort(_cacheX, _cacheY, mapLevel: _cacheL, _cacheSurface.Width, _cacheSurface.Height);
        m.MarkCacheRegion();
        m.UpdateStaticScene();
        LockedSurface locked = default;
        if (draw && _cacheSurface.Lock(ref locked) >= 0)
        {
            _ = PixelFormats.ColorFillSurfaceDescription(new Rect(0, 0, locked.Width, locked.Height), color: Color.Black, lockedSurface: locked);
            m.DrawStaticScene(in locked);
            _ = _cacheSurface.Unlock();
        }

        _ = m.SetViewPort(_sceneX, _sceneY, mapLevel: _sceneL, _sceneWidth, _sceneHeight);
        _cacheVersion = m.StaticVersion;
    }

    // Pan experiment: draws the static scene the original way and counts the pixels that differ
    // from the cached blit, near the border (32 pixels) and inside.
    private void VerifyCachedStatic(GameMap m, Surface surface, int X, int Y)
    {
        PixelFormat format = surface.GetPixelFormatId();
        if (_verifySurface is null || _verifySurface.GetPixelFormatId() != format)
        {
            _verifySurface?.Dispose();
            _verifySurface = new DataSurface(_sceneWidth, _sceneHeight, pixelFormatId: format, palette: null);
        }
        else if (_verifySurface.Width != _sceneWidth || _verifySurface.Height != _sceneHeight)
        {
            _ = _verifySurface.Resize(_sceneWidth, _sceneHeight);
        }

        m.UpdateStaticScene();
        LockedSurface fresh = default;
        if (_verifySurface.Lock(ref fresh) >= 0)
        {
            _ = PixelFormats.ColorFillSurfaceDescription(new Rect(0, 0, fresh.Width, fresh.Height), color: Color.Black, lockedSurface: fresh);
            m.DrawStaticScene(in fresh);
            LockedSurface shown = default;
            if (surface.Lock(ref shown, R: new Rect(X, Y, X + _sceneWidth, Y + _sceneHeight)) >= 0)
            {
                long edge = 0;
                long inner = 0;
                for (int row = 0; row < _sceneHeight; row++)
                {
                    int freshRow = fresh.DataIndex + (row * fresh.Pitch);
                    int shownRow = shown.DataIndex + (row * shown.Pitch);
                    for (int column = 0; column < _sceneWidth; column++)
                    {
                        int a = freshRow + (column * 2);
                        int b = shownRow + (column * 2);
                        if (fresh.Data[a] != shown.Data[b] || fresh.Data[a + 1] != shown.Data[b + 1])
                        {
                            bool border = row < 32 || column < 32 || row >= _sceneHeight - 32 || column >= _sceneWidth - 32;
                            if (border)
                            {
                                edge++;
                            }
                            else
                            {
                                inner++;
                            }
                        }
                    }
                }

                PanExperiment.VerifyEdgePixels += edge;
                PanExperiment.VerifyInnerPixels += inner;
                _ = surface.Unlock(shown);
            }

            _ = _verifySurface.Unlock();
        }

        BuildCacheList(m, draw: false);
    }

    // HSEngine.pas:4843
    public void ShowScene(int X, int Y, Surface? surface)
    {
        Rect r = default;
        Surface? target = surface;
        int targetX = X;
        int targetY = Y;
        try
        {
            object? mp = _hexSpriteMap;
            if (mp is not null)
            {
                // The field holds the map. The object-typed copy belongs to #150.
                GameMap m = (GameMap)mp;
                if (m.SetViewPort(_sceneX, _sceneY, mapLevel: _sceneL, _sceneWidth, _sceneHeight) && SceneChanged is not null)
                {
                    SceneChanged(this, EventArgs.Empty);
                }

                // Port extension: a scene larger than the map draws as the original does into
                // FCenteredSurface, then ShowCenteredMap centers the map on Target and fills the rest black.
                if (SceneExceedsMap)
                {
                    surface = VerifyCenteredSurface(target);
                    X = 0;
                    Y = 0;
                }
                else if (CenteredSurface is not null)
                {
                    CenteredSurface?.Dispose();
                    CenteredSurface = null;
                }

                if (PanExperiment.LayerMargin > 0 && surface == target)
                {
                    ShowLayeredScene(m, surface, X, Y);
                    return;
                }

                if (PanExperiment.CacheMargin > 0 && surface == target)
                {
                    ShowCachedScene(m, surface, X, Y);
                    return;
                }

                long started = System.Diagnostics.Stopwatch.GetTimestamp();
                VerifyStaticSurface(surface);
                r.Left = X;
                r.Right = _sceneWidth + X;
                r.Top = Y;
                r.Bottom = _sceneHeight + Y;
                LockedSurface lockedSurface = default;
                if (m.StaticSceneInvalid)
                {
                    PanExperiment.StaticRedraws++;
                    m.UpdateStaticScene();
                    m.UpdateDynamicScene();
                    if (surface.Lock(ref lockedSurface, r) >= 0)
                    {
                        m.DrawStaticScene(in lockedSurface);
                        m.DrawDynamicScene(ref lockedSurface);
                        _ = surface.Unlock(lockedSurface);
                    }

                    StaticSurfaceValid = false;
                }
                else
                {
                    if (StaticSurfaceValid)
                    {
                        _ = StaticSurface.BlitClipped(surface, X, Y);
                        m.UpdateDynamicScene();
                        if (surface.Lock(ref lockedSurface, r) >= 0)
                        {
                            m.DrawDynamicScene(ref lockedSurface);
                            _ = surface.Unlock(lockedSurface);
                        }
                    }
                    else
                    {
                        m.UpdateStaticScene();
                        if (StaticSurface.Lock(ref lockedSurface) >= 0)
                        {
                            m.DrawStaticScene(in lockedSurface);
                            _ = StaticSurface.Unlock();
                            StaticSurfaceValid = true;
                        }

                        if (StaticSurface.BlitClipped(surface, X, Y) >= 0)
                        {
                            m.UpdateDynamicScene();
                            if (surface.Lock(ref lockedSurface, r) >= 0)
                            {
                                m.DrawDynamicScene(ref lockedSurface);
                                _ = surface.Unlock(lockedSurface);
                            }
                        }
                    }
                }

                if (surface != target)
                {
                    ShowCenteredMap(target, targetX, targetY);
                }

                PanExperiment.ShowSceneMilliseconds += System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            }
        }
        catch
        {
            HostLog.CatchDialogAtCallSite(RtlHost.Logger, text: "Exception during MapViewer.ShowScene");
            ShowMessage("Exception during MapViewer.ShowScene");
        }
    }

    // Port extension: the original never showed a scene wider or taller than the map. SceneX and
    // SceneY keep the original clamp there, so the view port and the saved view stay the original's.
    public bool SceneExceedsMap => _hexSpriteMap is not null && (_sceneWidth > _hexSpriteMap.MaxPixelX - 32 || _sceneHeight > _hexSpriteMap.MaxPixelY - 32);

    // Port extension: the part of the scene that shows the map under the original clamp. On an axis
    // where the scene fits inside the map it spans the scene.
    public Rect GetMapSceneRectangle()
    {
        Rect r = default;
        if (_hexSpriteMap is not null)
        {
            r.Left = Math.Max(16 - _sceneX, 0);
            r.Top = Math.Max(16 - _sceneY, 0);
            r.Right = Math.Min(_hexSpriteMap.MaxPixelX - 16 - _sceneX, _sceneWidth);
            r.Bottom = Math.Min(_hexSpriteMap.MaxPixelY - 16 - _sceneY, _sceneHeight);
        }

        return r;
    }

    // Port extension: where ShowScene shows the map, centered in the scene. It equals
    // GetMapSceneRect when the scene fits inside the map.
    public Rect GetMapDisplayRectangle()
    {
        Rect r = GetMapSceneRectangle();
        int width = r.Right - r.Left;
        int height = r.Bottom - r.Top;
        r.Left = (_sceneWidth - width) >> 1;
        r.Top = (_sceneHeight - height) >> 1;
        r.Right = r.Left + width;
        r.Bottom = r.Top + height;
        return r;
    }

    // Port extension: turns a point of the shown scene into the scene point of the original clamp,
    // which the map mouse takes. A point outside the centered map gives false.
    public bool SceneToMapMouse(ref int X, ref int Y)
    {
        if (!SceneExceedsMap)
        {
            return true;
        }

        Rect shown = GetMapDisplayRectangle();
        if (X < shown.Left || X >= shown.Right || Y < shown.Top || Y >= shown.Bottom)
        {
            return false;
        }

        Rect source = GetMapSceneRectangle();
        X += source.Left - shown.Left;
        Y += source.Top - shown.Top;
        return true;
    }

    // Port extension: the scene-sized surface that ShowScene draws on when the scene exceeds the map.
    public Surface VerifyCenteredSurface(Surface? surface)
    {
        if (CenteredSurface is not null && CenteredSurface.GetPixelFormatId() != surface.GetPixelFormatId())
        {
            CenteredSurface?.Dispose();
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
    public void ShowCenteredMap(Surface? target, int X, int Y)
    {
        LockedSurface lockedSurface = default;
        Rect source = GetMapSceneRectangle();
        Rect shown = GetMapDisplayRectangle();
        if (target.Lock(ref lockedSurface, R: new Rect(X, Y, X + _sceneWidth, Y + _sceneHeight)) >= 0)
        {
            FillOutsideRectangle(shown, lockedSurface);
            _ = target.Unlock(lockedSurface);
        }

        _ = CenteredSurface.BlitClipped(target, sourceRectangle: source, X + shown.Left, Y + shown.Top);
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
