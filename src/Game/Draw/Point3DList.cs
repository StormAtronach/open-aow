#nullable disable warnings

namespace Aow.Game.Draw;

// FList, the owned points
public sealed class Point3DList : IDisposable
{

    private readonly List<Point3D?> _list;

    // aowFX.pas:93
    public Point3DList() => _list = [];

    // aowFX.pas:98
    public void Dispose()
    {
        for (int i = 0, last = _list.Count - 1; i <= last; i++)
        {
            _ = GetXYZ(i);
        }

        _list?.Clear();
    }

    // aowFX.pas:108
    public void Clear()
    {
        for (int i = 0, last = _list.Count - 1; i <= last; i++)
        {
            _ = GetXYZ(i);
        }

        _list.Clear();
    }

    // aowFX.pas:117
    public void Add(Point3D? xYZ) => _list.Add(xYZ);

    // aowFX.pas:122
    public void Delete(int index) => _list.RemoveAt(index);

    // aowFX.pas:128
    public Point3D? GetXYZ(int index) => index >= 0 && index < _list.Count ? _list[index] : null;

    // aowFX.pas:136
    public int GetCount() => _list.Count;

    public int Count => GetCount();

    // A reader passes the index of a point in the list. An index outside the list still reads as null,
    // and a reader that asks for one asks GetXYZ.
    public Point3D this[int index] => GetXYZ(index)!;

    internal static void ScatterPath(Point3DList list)
    {
        int previousJitterX = 0;
        int previousJitterY = 0;
        for (int i = 1, last = list.Count - 2; i <= last; i++)
        {
            Point3D? point = list[i];
            int jitterX = PresentationRandom.Draw(3);
            int jitterY = PresentationRandom.Draw(3);
            if (jitterX - previousJitterX > 1)
            {
                jitterX = previousJitterX + 1;
            }

            if (previousJitterX - jitterX > 1)
            {
                jitterX = previousJitterX - 1;
            }

            if (jitterY - previousJitterY > 1)
            {
                jitterY = previousJitterY + 1;
            }

            if (previousJitterY - jitterY > 1)
            {
                jitterY = previousJitterY - 1;
            }

            point.X = point.X + jitterX - 1;
            point.Y = point.Y + jitterY - 1;
            previousJitterX = jitterX;
            previousJitterY = jitterY;
        }
    }
}
