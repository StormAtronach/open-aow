#nullable disable warnings
namespace Aow.Game.Draw.Images;

public partial class CustomImageLibrary
{
    // ImageLib.pas:9890 uses Result as a temporary integer reference index.
    public LibraryImage? Get(int index)
    {
        LibraryImage? image = Images[index].Image;
        if (image is not null)
        {
            return image;
        }

        // ImageLib.pas:9890 follows a reference with no range check. A reference outside the
        // library is no image, the same rule as GetSafe at ImageLib.pas:9902.
        int reference = Images[index].Reference;
        return reference >= 0 && reference < _count ? Images[reference].Image : null;
    }

    public LibraryImage? GetSafe(int index)
    {
        if (index < 0 || index >= _count)
        {
            return null;
        }

        LibraryImage? image = Images[index].Image;
        if (image is not null)
        {
            return image;
        }

        int reference = Images[index].Reference;
        return reference >= 0 && reference < _count ? Images[reference].Image : null;
    }
}
