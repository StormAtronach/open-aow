// Translated from GFXE.pas.
using Aow.Rtl;
using static Aow.Rtl.DelphiStrings;
using static Aow.Rtl.DelphiTextCompare;

namespace Aow.Game.Draw;

// { The implementation list of image file classes (TList of TImageFileClass). }
public sealed class ImageFileClassList : DelphiList<ImageFileClass>
{
    // GFXE.pas:941
    internal ImageFileClass? GetClasses(int index) => this[index];

    // GFXE.pas:949
    public ImageFileClass? FindClass(string extension)
    {
        int index = 0;
        if (!IsEmpty(extension) && extension[0] == 46)
        {
            extension = Copy(extension, index: 2, count: extension.Length - 1);
        }

        // Every entry holds a registered class.
        while (index != Count && CompareText(List[index]!.Extension, extension) != 0)
        {
            index += 1;
        }

        return index != Count ? List[index] : null;
    }
}
