// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Draw.Images;

using static Aow.Rtl.DelphiStrings;

namespace Aow.Game.Units;

// { Interface declaration run owned by P1. }
public sealed class FaceResource(CustomNode? owner) : EngineResource(owner)
{
    public new const int ClassId = 131_696;
    private string _imageLibraryName = "";
    private int _imageIndex;
    private CustomImageLibrary? _imageLibrary;
    private int _references;

    public bool DeveloperOnly { get; private set; }

    // Ability.PAS:512
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        // The original leaves the library name out under the text-only mode of the translate stream.
        if (!persister.Translating())
        {
            _imageLibraryName = persister.String("ImageLibraryName", value: _imageLibraryName);
        }
        _imageIndex = persister.Int32("ImageIndex", value: _imageIndex);
        DeveloperOnly = persister.Boolean("DeveloperOnly", value: DeveloperOnly);
    }

    // Ability.PAS:482
    public override int AddRef()
    {
        if (_references == 0)
        {
            LinkToImageLibrary();
        }

        _references += 1;
        return _references;
    }

    // Ability.PAS:489
    public override int Release()
    {
        _references -= 1;
        if (_references == 0)
        {
            ReleaseImageLibrary();
        }

        return _references;
    }

    // Ability.PAS:496
    public LibraryImage? GetCellImage()
    {
        _ = AddRef();
        // The value can be missing here, see issue #636.
        LibraryImage? result = _imageLibrary![_imageIndex];
        _ = Release();
        return result;
    }

    // Ability.PAS:448
    // The resource list owns every resource of the game set.
    public int FaceResourceIndex() => Owner!.FindChildIndex(this);

    // Ability.PAS:451
    public void LinkToImageLibrary()
    {
        ReleaseImageLibrary();
        _imageLibrary = !IsEmpty(_imageLibraryName)
            ? GetEngine().GamePack.ImageLibraryManager.LinkToImageLibrary(ImageLibraryManagerCategories.Disk, fileName: _imageLibraryName)
            : null;
    }

    // Ability.PAS:459
    public void ReleaseImageLibrary()
    {
        if (_imageLibrary is not null)
        {
            if (!IsEmpty(_imageLibraryName))
            {
                GetEngine().GamePack.ImageLibraryManager.ReleaseImageLibrary(ImageLibraryManagerCategories.Disk, fileName: _imageLibraryName);
            }

            _imageLibrary = null;
        }
    }

    // Ability.PAS:469
    public void SetImageLibraryName(string value)
    {
        if (!IsEmpty(_imageLibraryName))
        {
            // { Original releases the old name even when this resource has no references. }
            GetEngine().GamePack.ImageLibraryManager.ReleaseImageLibrary(ImageLibraryManagerCategories.Disk, fileName: _imageLibraryName);
            _imageLibrary = null;
        }

        _imageLibraryName = value;
        if (!IsEmpty(_imageLibraryName) && _references != 0)
        {
            _imageLibrary = GetEngine().GamePack.ImageLibraryManager.LinkToImageLibrary(ImageLibraryManagerCategories.Disk, fileName: _imageLibraryName);
        }
    }

    // Ability.PAS:503
    public LibraryImage? FaceImage
    {
        get
        {
            CustomImageLibrary? images = _imageLibrary;
            return images?[_imageIndex];
        }
    }
}
