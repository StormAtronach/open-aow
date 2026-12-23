namespace Aow.Rtl;

// A rectangle (Delphi TRect). RectImage is its stored record.
public struct Rect(int left, int top, int right, int bottom)
{
    public int Left { get; set; } = left;
    public int Top { get; set; } = top;
    public int Right { get; set; } = right;
    public int Bottom { get; set; } = bottom;

    public readonly bool Intersect(in Rect other, out Rect result)
    {
        Rect intersection = new() { Left = Math.Max(Left, other.Left), Top = Math.Max(Top, other.Top), Right = Math.Min(Right, other.Right), Bottom = Math.Min(Bottom, other.Bottom) };
        bool isNonempty = intersection.Right > intersection.Left && intersection.Bottom > intersection.Top;
        result = isNonempty ? intersection : default;
        return isNonempty;
    }

    public readonly bool Union(in Rect right, out Rect result)
    {
        bool isNonempty = Right > Left && Bottom > Top, isOtherNonempty = right.Right > right.Left && right.Bottom > right.Top;
        result = !isNonempty ? isOtherNonempty ? right : default : !isOtherNonempty ? this : new Rect { Left = Math.Min(Left, right.Left), Top = Math.Min(Top, right.Top), Right = Math.Max(Right, right.Right), Bottom = Math.Max(Bottom, right.Bottom) };
        return isNonempty || isOtherNonempty;
    }
}
