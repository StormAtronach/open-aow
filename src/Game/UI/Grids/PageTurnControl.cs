#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from PageTurnCtrl.pas.
using System.Runtime.InteropServices;
using Aow.Game.Draw;
using Aow.Rtl;
using static Aow.Rtl.DelphiAssert;
using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.UI.Grids;

public sealed class PageTurnControl
{
    private readonly float _scale;
    private float _shade;
    private float _halfWidth;

    public int Speed { get; set; }

    private PageTurnMode _mode;
    private int _width;
    private int _height;
    private LockedSurface _source1;
    private int _sourceX1;
    private int _sourceY1;
    private LockedSurface _source2;
    private int _sourceX2;
    private int _sourceY2;
    private readonly float[] _inverseCos = new float[512];
    private float _radius;
    private float _shadow;
    private int _position;

    // PageTurnCtrl.pas:51
    public PageTurnControl()
    {
        _scale = (float)0.5;
        Speed = 2;
        _shade = 2;
        GenerateInverseCosTable();
    }

    // PageTurnCtrl.pas:60
    public void SetPageDimensions(int width, int height)
    {
        _width = width;
        _height = height;
        _halfWidth = _width >>> 1;
    }

    // PageTurnCtrl.pas:67
    public float GetInverseCos(float value)
    {
        Assert((double)value is >= -1 and <= 1, message: "", file: "PageTurnCtrl.pas", line: 85);
        if ((double)value >= 0)
        {
            return _inverseCos[Round((double)value * 511)];
        }
        else
        {
            double pi = Math.PI;
            return (float)((double)pi - _inverseCos[Round((double)-value * 511)]);
        }
    }

    // PageTurnCtrl.pas:90
    public void GenerateInverseCosTable()
    {
        float angle = 0;
        int i = 511;
        while ((double)angle < Math.PI / 2)
        {
            float cosValue = (float)Math.Cos(angle);
            float target = (float)((double)i / 511);
            if ((double)((double)cosValue - target) > 0)
            {
                _inverseCos[i] = angle;
            }
            else
            {
                i -= 1;
            }

            angle = (float)((double)angle + 1E-05);
        }
    }

    // PageTurnCtrl.pas:119
    public void BlitVerticalScanLine(int sourceX, int destinationX, int destinationY, in LockedSurface destination, int top, int bottom)
    {
        if (destination.ClipRectangle.Left <= destinationX && destinationX < destination.ClipRectangle.Right)
        {
            int sourceY = top;
            int y = destinationY + top;
            int height = bottom - top;
            if (y < destination.ClipRectangle.Top)
            {
                height -= destination.ClipRectangle.Top - y;
                sourceY += destination.ClipRectangle.Top - y;
                y = destination.ClipRectangle.Top;
            }

            if (height + y > destination.ClipRectangle.Bottom)
            {
                height -= height + y - destination.ClipRectangle.Bottom;
            }

            if (height > 0)
            {
                // The pointers of the original are byte indexes into the surfaces' memory.
                Span<byte> source;
                int sourceP;
                int sourcePitch;
                if (sourceX < _width * 2)
                {
                    source = _source1.Data;
                    sourceP = _source1.DataIndex + ((_sourceX1 + sourceX) * 2) + ((_sourceY1 + sourceY) * _source1.Pitch);
                    sourcePitch = _source1.Pitch;
                }
                else
                {
                    source = _source2.Data;
                    sourceP = _source2.DataIndex + ((sourceX - (_width * 2) + _sourceX2) * 2) + ((_sourceY2 + sourceY) * _source2.Pitch);
                    sourcePitch = _source2.Pitch;
                }

                byte[] destinationLocal = destination.Data;
                int destinationP = destination.DataIndex + (destinationX * 2) + (destination.Pitch * y);
                BlitColumn(source, source: sourceP, sourcePitch, destinationMemory: destinationLocal, destination: destinationP, destinationPitch: destination.Pitch, height);
            }
        }
    }

    // PageTurnCtrl.pas:151
    public void Start(PageTurnMode mode)
    {
        _mode = mode;
        switch (_mode)
        {
            case PageTurnMode.Left:
                _radius = _halfWidth;
                _shadow = (float)(_radius * 0.5);
                _position = _width;
                break;
            case PageTurnMode.Right:
                _radius = 1;
                _shadow = (float)(_radius * 0.5);
                _position = 0;
                break;
            case PageTurnMode.Open:
                _position = 0;
                break;
            case PageTurnMode.Close:
                _position = 180;
                break;
            default:
                break;
        }
    }

    // PageTurnCtrl.pas:164
    public bool UpdateScene()
    {
        switch (_mode)
        {
            case PageTurnMode.Left:
                _shade = (float)3.5;
                if (_position > 0)
                {
                    _position -= Speed;
                    if (_position < 0)
                    {
                        _position = 0;
                    }
                }
                else
                {
                    if ((double)_radius > 0)
                    {
                        double pi = Math.PI;
                        _radius = (float)(_radius - ((double)((double)(Speed * 1.25) * 2) / pi));
                        if ((double)_radius < 1)
                        {
                            _radius = 0;
                        }

                        _shadow = (float)(_radius * 0.5);
                    }
                }

                return (double)_radius >= 1;
            case PageTurnMode.Right:
                _shade = 2;
                if ((double)_radius < _halfWidth)
                {
                    double pi = Math.PI;
                    _radius = (float)(_radius + ((double)((double)(Speed * 1.5) * 2) / pi));
                    if ((double)_radius > _halfWidth)
                    {
                        _radius = _halfWidth;
                    }

                    _shadow = (float)(_radius * 0.5);
                }
                else
                {
                    _position += Speed;
                    if (_position > _width)
                    {
                        _position = _width;
                    }
                }

                return _position < _width;
            case PageTurnMode.Open:
                _position += Speed;
                if (_position > 180)
                {
                    _position = 180;
                }

                return _position < 180;
            case PageTurnMode.Close:
                _position -= Speed;
                if (_position < 0)
                {
                    _position = 0;
                }

                return _position > 0;
            default:
                return false;
        }
    }

    // PageTurnCtrl.pas:215
    public void RenderLeftRightScene(int X, int Y, in LockedSurface destination)
    {
        Rect r = default;
        if ((double)_radius >= 1)
        {
            float height = (float)((double)_shadow * _scale);
            float width = (float)((double)_radius * _scale);
            r.Left = _sourceX1;
            r.Top = _sourceY1;
            r.Right = _sourceX1 + _width + _position;
            r.Bottom = _sourceY1 + _height;
            _ = LockedSurface.BlitSurfaceDescriptionRectangleClipped(_source1, sourceRectangle: r, destination, X, Y);
            r.Left = _sourceX2 + _width + _position;
            r.Top = _sourceY2;
            r.Right = (_width * 2) + _sourceX2;
            r.Bottom = _sourceY2 + _height;
            _ = LockedSurface.BlitSurfaceDescriptionRectangleClipped(_source2, sourceRectangle: r, destination, X + _width + _position, Y);
            double pi = Math.PI;
            int originalLength = Round((double)((double)pi * _radius) * 0.25);
            double mathPI = Math.PI;
            int arcLength = Round((double)((double)mathPI * _radius) * 0.25);
            int sourceBase = _width + _position;
            float radiusFactor = (float)((double)(2 / Math.PI) * arcLength);
            int baseX = X + _width + _position;
            int span = Round(_shadow);
            int limit = _width - _position;
            float step = (float)((double)1 / _shadow);
            float cosValue = 0;
            int sourceOffset = 0;
            int i = 0;
            int offset;
            float angle;
            while (sourceOffset < limit && i < span)
            {
                angle = GetInverseCos(cosValue);
                sourceOffset = arcLength - Round((double)radiusFactor * angle);
                offset = Round((double)height - ((double)Math.Sin(angle) * height));
                if (sourceOffset < limit)
                {
                    if (arcLength - sourceOffset + arcLength < limit)
                    {
                        BlitVerticalScanLine(sourceBase + sourceOffset, X + _width + _position + i, Y - offset, destination, top: _height - Round(width), bottom: _height);
                    }
                    else
                    {
                        BlitVerticalScanLine(sourceBase + sourceOffset, baseX + i, Y - offset, destination, top: 0, bottom: _height);
                    }
                }

                cosValue = (float)((double)cosValue + step);
                i += 1;
            }

            double pi2 = Math.PI;
            arcLength = Round((double)((double)pi2 * _radius) * 0.25);
            sourceBase = (_width * 3) - _position - arcLength;
            radiusFactor = (float)((double)(2 / Math.PI) * arcLength);
            baseX = X + _width + _position;
            span = Round(_shadow);
            i = span;
            cosValue = 1;
            limit = (_width * 2) - sourceBase;
            while (sourceOffset >= limit && i >= 0)
            {
                angle = GetInverseCos(cosValue);
                sourceOffset = -Round((double)radiusFactor * angle);
                offset = Round((double)((double)Math.Sin(angle) * height) + height);
                if (sourceOffset >= limit)
                {
                    BlitVerticalScanLine(sourceBase + sourceOffset, baseX + i, Y - offset, destination, top: 0, bottom: _height);
                }

                cosValue = (float)((double)cosValue - step);
                i -= 1;
            }

            double pi3 = Math.PI;
            arcLength = Round((double)((double)((double)pi3 * _radius) * 0.25) * _shade);
            sourceBase = (_width * 3) - _position - (originalLength * 2) - arcLength;
            span = Round((double)_shadow * _shade);
            baseX = X + _width + _position - span;
            height = (float)((double)((double)_shadow * _scale) * 3.4142);
            width = (float)((double)((double)_radius * _scale) * 0.707);
            limit = (_width * 2) - sourceBase;
            sourceOffset = Round(arcLength);
            i = span;
            cosValue = 0;
            step = (float)((double)0.707 / ((double)_shadow * _shade));
            if ((double)step > 1)
            {
                step = 1;
            }

            while (sourceOffset >= limit && i >= 0)
            {
                angle = GetInverseCos(cosValue);
                double pi4 = Math.PI;
                double pi5 = Math.PI;
                sourceOffset = Round((double)(arcLength * ((double)angle - ((double)pi4 / 4))) * (4 / pi5));
                offset = Round((double)((double)Math.Sin(angle) * height) - width);
                if (sourceOffset >= limit)
                {
                    BlitVerticalScanLine(sourceBase + sourceOffset, baseX + i, Y - offset, destination, top: 0, bottom: _height);
                }

                cosValue = (float)((double)cosValue + step);
                i -= 1;
            }

            baseX = X + _width + _position - (span * 2);
            sourceOffset = 0;
            i = span;
            while (sourceOffset >= limit && i >= 0 && (double)cosValue > 0)
            {
                cosValue = (float)((double)cosValue - step);
                angle = GetInverseCos(cosValue);
                double pi4 = Math.PI;
                double pi5 = Math.PI;
                sourceOffset = -Round((double)(arcLength * (4 / pi4)) * ((double)angle - ((double)pi5 / 4)));
                offset = Round((double)(1 - Math.Sin(angle)) * height);
                if (sourceOffset >= limit)
                {
                    BlitVerticalScanLine(sourceBase + sourceOffset, baseX + i, Y - offset, destination, top: 0, bottom: _height);
                }

                i -= 1;
            }

            r.Left = _sourceX2;
            r.Top = _sourceY2;
            r.Right = _sourceX2 + _width - _position - Round(originalLength * ((double)((double)2 * _shade) + 2));
            r.Bottom = _sourceY2 + _height;
            if (r.Right > r.Left)
            {
                _ = LockedSurface.BlitSurfaceDescriptionRectangleClipped(_source2, sourceRectangle: r, destination, baseX - (r.Right - r.Left), Y);
            }
        }
    }

    // PageTurnCtrl.pas:324
    public void RenderOpenCloseScene(int X, int Y, in LockedSurface destination)
    {
        Rect r = default;
        r.Left = _sourceX2 + _width;
        r.Top = _sourceY2;
        r.Right = _sourceX2 + (_width * 2);
        r.Bottom = _sourceY2 + _height;
        _ = LockedSurface.BlitSurfaceDescriptionRectangleClipped(_source2, sourceRectangle: r, destination, X + _width, Y);
        double pi = Math.PI;
        int height = Round((double)Math.Sin((double)(_position * pi) / 180) * _width);
        double mathPI = Math.PI;
        int width = Round((double)Math.Cos((double)(_position * mathPI) / 180) * _width);
        int baseX;
        float step;
        float sourceX;
        int offset;
        if (width > 0)
        {
            step = (float)((double)_width / width);
            baseX = X + _width;
            int pageWidth = _width;
            sourceX = pageWidth;
            for (int i = 0; i <= width - 1; i++)
            {
                offset = Round((double)((double)((double)i / width) * height) * _scale);
                BlitVerticalScanLine(Round(sourceX), baseX + i, Y - offset, destination, top: 0, bottom: _height);
                sourceX = (float)((double)sourceX + step);
            }
        }
        else
        {
            if (width < 0)
            {
                width = -width;
                step = (float)((double)_width / width);
                baseX = X + _width;
                sourceX = _width * 3;
                for (int i = 0; i <= width - 1; i++)
                {
                    offset = Round((double)((double)((double)i / width) * height) * _scale);
                    BlitVerticalScanLine(Round(sourceX), baseX - i, Y - offset, destination, top: 0, bottom: _height);
                    sourceX = (float)((double)sourceX - step);
                }
            }
        }
    }

    // PageTurnCtrl.pas:387
    public Rect RenderScene(int x, int y, in LockedSurface destination, int x1, int y1, in LockedSurface source1, int x2, int y2, in LockedSurface source2)
    {
        Rect area = default;
        switch (_mode)
        {
            case PageTurnMode.Left:
                _source1 = source1;
                _sourceX1 = x1;
                _sourceY1 = y1;
                _source2 = source2;
                _sourceX2 = x2;
                _sourceY2 = y2;
                RenderLeftRightScene(x, y, destination);
                area.Left = x;
                area.Right = x + (_width * 2);
                area.Top = y - (Round((double)_scale * _radius) + 1);
                area.Bottom = y + _height;
                break;
            case PageTurnMode.Right:
                _source1 = source2;
                _sourceX1 = x2;
                _sourceY1 = y2;
                _source2 = source1;
                _sourceX2 = x1;
                _sourceY2 = y1;
                RenderLeftRightScene(x, y, destination);
                area.Left = x;
                area.Right = x + (_width * 2);
                area.Top = y - (Round((double)_scale * _radius) + 1);
                area.Bottom = y + _height;
                break;
            case PageTurnMode.Open:
                _source1 = source1;
                _sourceX1 = x1;
                _sourceY1 = y1;
                _source2 = source2;
                _sourceX2 = x2;
                _sourceY2 = y2;
                RenderOpenCloseScene(x, y, destination);
                area.Left = x;
                area.Right = x + (_width * 2);
                double pi = Math.PI;
                double sin = Math.Sin((double)(_position * pi) / 180);
                area.Top = y - Round((double)((double)((double)sin * _scale) * _width) + 1);
                area.Bottom = y + _height;
                break;
            case PageTurnMode.Close:
                _source1 = source2;
                _sourceX1 = x2;
                _sourceY1 = y2;
                _source2 = source1;
                _sourceX2 = x1;
                _sourceY2 = y1;
                RenderOpenCloseScene(x, y, destination);
                area.Left = x;
                area.Right = x + (_width * 2);
                double mathPI = Math.PI;
                double mathSin = Math.Sin((double)(_position * mathPI) / 180);
                area.Top = y - Round((double)((double)((double)mathSin * _scale) * _width) + 1);
                area.Bottom = y + _height;
                break;
            default:
                break;
        }

        return area;
    }

    // PageTurnCtrl.pas BltColumn at 5580ACC8. Height is unsigned, so a count of 0 still copies one pixel.
    // BlitVerticalScanLine is the only caller. It calls this only when height is positive (PageTurnControl.cs:107, PageTurnCtrl.pas:160).
    // The pair loop and the trailing pixel write the same words. One copy site is what the layout census allows.
    // Internal so a test can pass height 0 and record the routine. The zero case is not a frame the game draws.
    internal static void BlitColumn(ReadOnlySpan<byte> sourceMemory, int source, int sourcePitch, Span<byte> destinationMemory, int destination, int destinationPitch, int height)
    {
        uint count = (uint)height;
        if (count == 0)
        {
            count = 1;
        }

        do
        {
            ushort pixel = MemoryMarshal.Read<ushort>(sourceMemory.Slice(source, length: 2));
            MemoryMarshal.Write(destinationMemory.Slice(destination, length: 2), value: in pixel);
            source += sourcePitch;
            destination += destinationPitch;
            count--;
        }
        while (count != 0);
    }
}
