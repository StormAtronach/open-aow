// Translated from HSEngine.pas.
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.World.Movement;

// The steps of a path (Delphi TXYLList with the move cost in each item's flag byte), with the
// default item of TXYLList and its run-length encoded stream form.
public class PathStepList : DefaultItemList<PathStep>
{
    // HSEngine.pas:1578
    public PathStepList() => Default = PathStep.None;

    // HSEngine.pas:1614
    public int AddMapCoordinate(int x, int y, int mapLevel) => Add(new PathStep(Location: new MapCoordinate((sbyte)x, (sbyte)y, (sbyte)mapLevel), MoveCost: 0));

    // HSEngine.pas:1709
    public int IndexOfMapCoordinate(int x, int y, int mapLevel)
    {
        int result = 0;
        while (result < Count && (List[result].Location.X != x || List[result].Location.Y != y || List[result].Location.MapLevel != mapLevel))
        {
            result += 1;
        }

        return result == Count ? -1 : result;
    }

    // HSEngine.pas:1828
    // The default, the count, then each item, where an item equal to the default is followed by
    // the length of its run of defaults. Items are the four bytes of PathStepImage, compared as
    // steps, which covers all four bytes.
    public void LoadFromStream(Stream stream)
    {
        int count = default;
        int run = default;
        Clear();
        Default = ReadStep(stream);
        stream.ReadExactly(Bytes.Of(ref count));
        SetCapacity(count);
        while (count != Count)
        {
            PathStep step = ReadStep(stream);
            if (step == Default)
            {
                stream.ReadExactly(Bytes.Of(ref run));
                SetCount(Count + run);
            }
            else
            {
                _ = Add(step);
            }
        }
    }

    // HSEngine.pas:1850
    public void SaveToStream(Stream stream)
    {
        int index;
        int count = Count;
        int DefaultRun()
        {
            int result = 0;
            int runEnd = index;
            while (runEnd < Count && List[runEnd] == Default)
            {
                result += 1;
                runEnd += 1;
            }

            return result;
        }

        index = 0;
        WriteStep(stream, step: Default);
        stream.Write(Bytes.Of(ref count));
        while (Count != index)
        {
            int run = DefaultRun();
            if (run > 0)
            {
                WriteStep(stream, step: Default);
                stream.Write(Bytes.Of(ref run));
                index += run;
            }
            else
            {
                WriteStep(stream, step: List[index]);
                index += 1;
            }
        }
    }

    private static PathStep ReadStep(Stream stream) => PathStepImage.Read(stream).ToValue();

    private static void WriteStep(Stream stream, PathStep step) => PathStepImage.From(step).Write(stream);
}
