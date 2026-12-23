// Translated from ImageLib.pas.
using Aow.Rtl;
using static Aow.Rtl.Heap;

namespace Aow.Game.Draw.Images;

public sealed class PaletteManager : IDisposable
{
    internal List<LibraryImagePalette> Palettes { get; }

    // ImageLib.pas:6984
    internal int GetCount() => Palettes.Count;

    // ImageLib.pas:6989
    internal LibraryImagePalette GetPalette(int index) => Palettes[index];

    // ImageLib.pas:6994
    internal void UpdateIndices()
    {
        for (int i = 0, last = Palettes.Count - 1; i <= last; i++)
        {
            Palettes[i].IndexValue = i;
        }
    }

    // ImageLib.pas:6971
    public PaletteManager() => Palettes = [];

    // ImageLib.pas:6977
    public void Dispose()
    {
        Clear();
        Palettes?.Clear();
    }

    // ImageLib.pas:7001
    public void LoadFromStream(Stream stream)
    {
        int count = default;
        Clear();
        stream.ReadExactly(Bytes.Of(ref count));
        for (int i = 0, last = count - 1; i <= last; i++)
        {
            LibraryImagePalette palette = new();
            palette.LoadFromStream(stream);
            Palettes.Add(palette);
            palette.IndexValue = i;
        }
    }

    // ImageLib.pas:7017
    public void SaveToStream(Stream stream)
    {
        stream.Write(ValueBytes(Palettes.Count, count: 4));
        for (int i = 0, last = Palettes.Count - 1; i <= last; i++)
        {
            Palettes[i].SaveToStream(stream);
        }
    }

    // ImageLib.pas:7025
    public void Clear()
    {
        foreach (LibraryImagePalette palette in Enumerable.Reverse(Palettes))
        {
            palette?.Dispose();
        }

        Palettes.Clear();
    }

    // ImageLib.pas:7033
    public LibraryImagePalette LinkToPalette(int index)
    {
        LibraryImagePalette result = Palettes[index];
        result.RefCount += 1;
        return result;
    }

    // ImageLib.pas:7039
    public LibraryImagePalette RegisterPalette(Palette palette)
    {
        int index = Palettes.Count;
        bool found = false;
        while (index != 0 && !found)
        {
            index -= 1;
            found = palette.Compare(Palettes[index].Palette);
        }
        if (!found)
        {
            LibraryImagePalette newPalette = new();
            newPalette.Palette.Assign(palette);
            newPalette.IndexValue = Palettes.Count;
            newPalette.RefCount = 1;
            Palettes.Add(newPalette);
            return newPalette;
        }
        else
        {
            LibraryImagePalette storedPalette = Palettes[index];
            storedPalette.RefCount += 1;
            return Palettes[index];
        }
    }

    // ImageLib.pas:7068
    public void UnregisterPalette(int index)
    {
        LibraryImagePalette palette = Palettes[index];
        palette.RefCount -= 1;
        if (palette.RefCount <= 0)
        {
            Palettes.RemoveAt(index);
            UpdateIndices();
            palette?.Dispose();
        }
    }

    public int Count => GetCount();

}
