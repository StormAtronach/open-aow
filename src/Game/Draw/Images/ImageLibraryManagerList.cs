// Translated from ImageLib.pas.
using Aow.Engine.Collections;

using Aow.Rtl;
using static Aow.Rtl.DelphiTextCompare;

namespace Aow.Game.Draw.Images;

// library file names (upper case, relative to the search path) with their TILManagerObject.
// FHashTable (the objects by name), FOwner
public sealed class ImageLibraryManagerList(ImageLibraryManager owner) : DelphiStringList<ImageLibraryManagerObject>
{
    internal Dictionary<string, ImageLibraryManagerObject?> HashTable { get; } = [with(AnsiCompareComparer.Instance)];

    private readonly ImageLibraryManager _owner = owner;

    // ImageLib.pas:8102
    // { Original bug: the inherited destructor does not call Clear, so the TILManagerObjects and
    //   their libraries are never freed. }
    public override void Dispose() => base.Dispose();

    // ImageLib.pas:8108
    // Every file name in the list has its object.
    public CustomImageLibrary? GetImageLibrary(int index) => Objects[index]!.ImageLibrary;

    // ImageLib.pas:8113
    public void UnloadImageLibrary()
    {
        for (int i = Count - 1; i >= 0; i--)
        {
            ImageLibraryManagerObject? managerObject = Objects[i];
            if (managerObject is not null && managerObject.ImageLibrary is not null)
            {
                managerObject.ImageLibrary.ReleaseDiscardableImageData();
            }
        }
    }

    // ImageLib.pas:8126
    public ImageLibraryManagerObject AddImageLibraryFile(string fileName)
    {
        ImageLibraryManagerObject managerObject = new();
        fileName = UpperCase(fileName);
        _ = AddObject(fileName, item: managerObject);
        HashTables.Add(HashTable, key: fileName, value: managerObject);
        return managerObject;
    }

    // ImageLib.pas:8139
    // { Original bug: the object is deleted from the hash table instead of added, so LinkToIL never
    //   finds the owned libraries. }
    public ImageLibraryManagerObject AddImageLibraryManagerObject(string name, CustomImageLibrary imageLibrary)
    {
        string key = UpperCase(name);
        ImageLibraryManagerObject managerObject = new()
        {
            ImageLibrary = imageLibrary
        };
        _ = AddObject(key, item: managerObject);
        _ = HashTable.Remove(key);
        return managerObject;
    }

    // ImageLib.pas:8153
    public override void Delete(int index)
    {
        ImageLibraryManagerObject? managerObject = Objects[index];
        managerObject?.ImageLibrary?.Dispose();

        string key = Strings[index];
        _ = HashTable.Remove(key);
        base.Delete(index);
    }

    // ImageLib.pas:8167
    public override void Clear()
    {
        HashTable.Clear();
        for (int i = Count - 1; i >= 0; i--)
        {
            ImageLibraryManagerObject? managerObject = Objects[i];
            managerObject?.ImageLibrary?.Dispose();
        }

        base.Clear();
    }

    // ImageLib.pas:8187
    // { Links to the library of FileName (relative to the search path), loading it on the first link.
    //   The original clears FileName at the end (a second @LStrClr of the parameter). }
    public CustomImageLibrary? LinkToImageLibrary(string fileName)
    {
        fileName = UpperCase(fileName);
        _ = HashTable.TryGetValue(fileName, out ImageLibraryManagerObject? managerObject);
        if (managerObject is not null)
        {
            managerObject.RefCount += 1;
            if (managerObject.ImageLibrary is null)
            {
                managerObject.ImageLibrary = new ImageLibrary(null)
                {
                    GameEngine = _owner.GameEngine,
                    LoadOnDemand = true
                };
                try
                {
                    managerObject.ImageLibrary.LoadFromFile(_owner.SearchPath + fileName);
                }
                catch (Exception error)
                {
                    string text = $"Error loading: {_owner.SearchPath}{fileName}";
                    HostLog.CaughtFailure(RtlHost.Logger, error: error, text: text);
                    throw new IOException(text);
                }
            }

            return managerObject.ImageLibrary;
        }
        else
        {
            return null;
        }
    }

    // ImageLib.pas:8213
    public bool ReleaseImageLibrary(string fileName)
    {
        fileName = UpperCase(fileName);
        _ = HashTable.TryGetValue(fileName, out ImageLibraryManagerObject? managerObject);
        if (managerObject is not null)
        {
            managerObject.RefCount -= 1;
            // A face or a flag link lasts for one draw. Dropping the pixels there makes the next
            // frame open the library again. The editor still drops them with the last link.
            if (managerObject.RefCount == 0 && _owner.GameEngine?.MapIsEditing == true)
            {
                // The link that is released here loaded the library.
                managerObject.ImageLibrary!.ReleaseDiscardableImageData();
            }

            return true;
        }
        else
        {
            return false;
        }
    }

    // ImageLib.pas:8229
    public override void LoadFromStream(Stream stream)
    {
        int count = default;
        string name = "";
        stream.ReadExactly(Bytes.Of(ref count));
        for (int i = 0, last = count - 1; i <= last; i++)
        {
            LibraryDrawing.ReadStringFromStream(ref name, stream);
            CustomImageLibrary imageLibrary = new ImageLibrary(null) { GameEngine = _owner.GameEngine };
            imageLibrary.LoadFromStream(stream);
            _ = AddImageLibraryManagerObject(name, imageLibrary);
        }
    }

    // ImageLib.pas:8245
    public override void SaveToStream(Stream stream)
    {
        int index = Count;
        stream.Write(Bytes.Of(ref index));
        index = 0;
        int last = Count - 1;
        for (; index <= last; index += 1)
        {
            LibraryDrawing.WriteStringToStream(Strings[index], stream);
            // Every file name in a written list has its object with a library.
            Objects[index]!.ImageLibrary!.SaveToStream(stream);
        }
    }
}
