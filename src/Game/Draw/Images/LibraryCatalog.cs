#nullable disable warnings

namespace Aow.Game.Draw.Images;

internal static class LibraryCatalog
{
    internal static LibraryImageClass? FindLibraryImageClass(int classId)
    {
        bool found = false;
        int index = 0;
        while (index < ImageLibraries.LibraryImageClasses.Count && !found)
        {
            found = classId == ImageLibraries.LibraryImageClasses[index].ClassId;
            index += 1;
        }

        return found ? ImageLibraries.LibraryImageClasses[index - 1] : null;
    }
}
