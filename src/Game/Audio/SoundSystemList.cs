// Translated from Sound.pas.
using Aow.Rtl;
using static Aow.Rtl.DelphiTextCompare;

namespace Aow.Game.Audio;

// the registered sound system classes
public sealed class SoundSystemList : DelphiList<SoundSystemClass>
{
    // Sound.pas:1293
    public SoundSystemClass? Find(string name)
    {
        int index = 0;
        // Only classes are registered, so every slot below the count holds one.
        while (index != Count && CompareText(name, List[index]!.Name) != 0)
        {
            index += 1;
        }

        return index != Count ? List[index] : null;
    }
}
