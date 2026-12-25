using Aow.Game.Host;

namespace Aow.Platform;

/// <summary>
/// The magnifier between the image and the glass. Two fingers zoom about their midpoint and pan.
/// The game knows nothing of it: the image is drawn through it, and every point goes back through it.
/// Glass points are output pixels. Image points are output pixels of the unmagnified view.
/// </summary>
public sealed class ScreenView
{
    public const float MaximumZoom = 4;
    // A view this close to the whole image shows the whole image.
    private const float SnapZoom = 1.08f;

    private readonly List<(ulong Finger, float X, float Y)> _fingers = [];
    private float _offsetX, _offsetY, _lift;
    private float _panX, _panY;
    private (float X, float Y, float Span) _applied;
    private bool _pinching;

    public float Zoom { get; private set; } = 1;

    /// <summary>Takes a finger. True when it belongs to the pinch, and nothing else uses it then.</summary>
    public bool Down(ulong finger, float x, float y, bool mayPinch)
    {
        if (_pinching)
        {
            return true;
        }

        _fingers.Add((finger, x, y));
        if (_fingers.Count != 2 || !mayPinch)
        {
            return _fingers.Count > 1;
        }

        _pinching = true;
        _applied = Pair();
        return true;
    }

    /// <summary>True when the move belongs to a pinch. <see cref="Apply"/> gives it effect.</summary>
    public bool Move(ulong finger, float x, float y)
    {
        int index = _fingers.FindIndex(entry => entry.Finger == finger);
        if (index >= 0)
        {
            _fingers[index] = (finger, x, y);
        }

        return _pinching;
    }

    /// <summary>Moves the view by what both fingers did since the last call. The two report one after
    /// the other, and the midpoint drifts when each makes a step.</summary>
    public void Apply(DisplayViewport viewport)
    {
        if (!_pinching || _fingers.Count < 2)
        {
            return;
        }

        (float oldX, float oldY, float oldSpan) = _applied;
        _applied = Pair();
        (float newX, float newY, float newSpan) = _applied;

        float zoom = Math.Clamp(Zoom * (newSpan / Math.Max(oldSpan, 1)), 1, MaximumZoom);
        // The image point under the midpoint stays under it.
        _offsetX = oldX - ((oldX - _offsetX) * (zoom / Zoom));
        _offsetY = oldY + _lift - ((oldY + _lift - _offsetY) * (zoom / Zoom));
        Zoom = zoom;
        Clamp(viewport);

        float wantedX = _offsetX + newX - oldX, wantedY = _offsetY + newY - oldY;
        (_offsetX, _offsetY) = (wantedX, wantedY);
        Clamp(viewport);
        _panX += (wantedX - _offsetX) / (Zoom * viewport.Scale);
        _panY += (wantedY - _offsetY) / (Zoom * viewport.Scale);
    }

    /// <summary>True when the finger belonged to a pinch. The pinch lasts until both fingers lift.</summary>
    public bool Up(ulong finger)
    {
        bool pinched = _pinching;
        _ = _fingers.RemoveAll(entry => entry.Finger == finger);
        if (_fingers.Count == 0)
        {
            _pinching = false;
        }

        if (pinched && _fingers.Count < 2 && Zoom < SnapZoom)
        {
            (Zoom, _offsetX, _offsetY) = (1, 0, 0);
        }

        return pinched;
    }

    /// <summary>Forgets the fingers and keeps the view.</summary>
    public void ReleaseFingers()
    {
        _fingers.Clear();
        _pinching = false;
        (_panX, _panY) = (0, 0);
    }

    /// <summary>The whole image pixels that the fingers moved past the end of the view since the last call.</summary>
    public (int X, int Y) TakePan()
    {
        int x = (int)_panX, y = (int)_panY;
        _panX -= x;
        _panY -= y;
        return (x, y);
    }

    /// <summary>Raises the view so that the keyboard does not cover the image rows from top to bottom.</summary>
    public void LiftAbove(int top, int bottom, DisplayViewport viewport)
    {
        float glassTop = GlassRow(top, viewport);
        float glassBottom = GlassRow(bottom, viewport);
        // A keyboard in landscape covers a little more than the lower half.
        _lift = glassBottom > viewport.OutputHeight * 0.35f ? Math.Max(0, glassTop - (viewport.OutputHeight * 0.1f)) : 0;
    }

    public void Lower() => _lift = 0;

    public (float X, float Y) ToImage(float x, float y) => ((x - _offsetX) / Zoom, (y + _lift - _offsetY) / Zoom);

    /// <summary>The glass row of an image row.</summary>
    public float GlassRow(int row, DisplayViewport viewport) => ((viewport.Top + (row * viewport.Scale)) * Zoom) + _offsetY;

    /// <summary>The image's place on the glass.</summary>
    public (float X, float Y, float Width, float Height) Place(DisplayViewport viewport)
    {
        Clamp(viewport);
        return ((viewport.Left * Zoom) + _offsetX, (viewport.Top * Zoom) + _offsetY - _lift,
            viewport.Width * viewport.Scale * Zoom, viewport.Height * viewport.Scale * Zoom);
    }

    private (float X, float Y, float Span) Pair()
    {
        (_, float ax, float ay) = _fingers[0];
        (_, float bx, float by) = _fingers[1];
        return ((ax + bx) / 2, (ay + by) / 2, MathF.Sqrt(((ax - bx) * (ax - bx)) + ((ay - by) * (ay - by))));
    }

    // The image covers the glass where it is large enough, and is centered where it is not.
    private void Clamp(DisplayViewport viewport)
    {
        _offsetX = ClampAxis(_offsetX, start: viewport.Left, length: viewport.Width * viewport.Scale, glass: viewport.OutputWidth);
        _offsetY = ClampAxis(_offsetY, start: viewport.Top, length: viewport.Height * viewport.Scale, glass: viewport.OutputHeight);
    }

    private float ClampAxis(float offset, int start, int length, int glass)
    {
        // At the whole image the view is the viewport itself, to the pixel.
        if (Zoom == 1)
        {
            return 0;
        }

        float first = start * Zoom, size = length * Zoom;
        return size >= glass ? Math.Clamp(offset, glass - size - first, -first) : ((glass - size) / 2) - first;
    }
}
