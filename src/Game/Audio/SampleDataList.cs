// Translated from Sound.pas.
using Aow.Rtl;
using static Aow.Rtl.DelphiTextCompare;

namespace Aow.Game.Audio;

// the loaded TSampleData
public sealed class SampleDataList : DelphiList<SampleData>
{
    // Sound.pas:659
    public SampleData? Find(string name)
    {
        int index = 0;
        // The list holds no empty slot.
        while (index != Count && CompareText(name, List[index]!.Name) != 0)
        {
            index += 1;
        }

        return index != Count ? List[index] : null;
    }
}
