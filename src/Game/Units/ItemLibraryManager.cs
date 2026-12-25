// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Formats.Tree;

using Aow.Game.Magic.Abilities;

using Aow.Game.Saves;

using Aow.Rtl;
using static Aow.Rtl.DelphiPaths;
using static Aow.Rtl.DelphiStrings;
using static Aow.Rtl.DelphiTextCompare;

namespace Aow.Game.Units;

// system library, libraries
public sealed class ItemLibraryManager : EngineObject
{
    // Army.PAS:4967
    public ItemLibraryManager(CustomNode? owner) : base(owner)
    {
        SystemLibrary = new ItemLibrary(null) { Holder = CreationHolder() };
        Libraries = new OwningNode(null) { Holder = CreationHolder() };
    }

    public ItemLibrary SystemLibrary { get; }
    public OwningNode Libraries { get; }

    private readonly List<ItemLibrary> _writeRefusals = [];

    // Army.PAS:4974
    public override void Dispose()
    {
        Libraries.Dispose();
        SystemLibrary.Dispose();
        base.Dispose();
    }

    // Army.PAS:4981
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        // Under the text-only mode of the translate stream the original visits the system library
        // in place and touches no file.
        if (persister.Translating())
        {
            persister.Object("SystemLibrary", objectValue: SystemLibrary);
            return;
        }

        string directory = ExtractFilePath(GetEngine().HssFileName);
        if (persister.Loading)
        {
            ReadUserLibraries();
            if (persister.Has("SystemLibrary"))
            {
                persister.Object("SystemLibrary", objectValue: SystemLibrary);
            }
            else
            {
                GetEngine().ReadFromFile($"{directory}ITEMS.PFS", SystemLibrary, progress: null);
            }
        }
        else
        {
            if (!GetEngine().WriteToFile($"{directory}ITEMS.PFS", SystemLibrary, progress: null))
            {
                persister.Object("SystemLibrary", objectValue: SystemLibrary);
            }

            WriteUserLibraries();
        }
    }

    // Army.PAS:5002
    public ItemLibrary this[int index] => Libraries.GetChildInRange<ItemLibrary>(index);

    // Army.PAS:5007
    public int GetCount() => Libraries.Count;

    // Army.PAS:5012
    public void ReadUserLibraries()
    {
        Libraries.Clear();
        _writeRefusals.Clear();
        _ = Libraries.AddChild(SystemLibrary);
        // Both extensions list, and a list present in both forms loads its own document once
        // (own-formats.md 4.2).
        foreach (string listed in FileBoundary.FindDocuments($"{GetEngine().StartupDirectory}User\\", kind: DocumentKind.ItemList))
        {
            ItemLibrary itemLibrary = new(null) { Holder = CreationHolder() };
            string fileName = $"{GetEngine().StartupDirectory}User\\{listed}";
            try
            {
                List<DroppedObject> dropped = [];
                itemLibrary.LoadFromFile(fileName, dropped);
                if (dropped.Count != 0)
                {
                    _writeRefusals.Add(itemLibrary);
                    GetEngine().DeferUserMessage($"The item list {listed} loaded without {dropped.Count} objects. Its file will not be written again.");
                }

                itemLibrary.SetOwner(Libraries);
            }
            catch (GameFileErrorException error)
            {
                GetEngine().DeferUserMessage($"The item list {listed} was not loaded: {error.Message}");
                itemLibrary.Dispose();
            }
            catch
            {
                itemLibrary.Dispose();
            }
        }
    }

    // Army.PAS:5033
    public void WriteUserLibraries()
    {
        for (int i = 1, last = Libraries.Count - 1; i <= last; i++)
        {
            ItemLibrary itemLibrary = this[i];
            string name = itemLibrary.GetName();
            string extension = FileBoundary.WriteExtension(DocumentKind.ItemList);
            string fileName = $"{name}{extension}";
            if (_writeRefusals.Contains(itemLibrary))
            {
                InvalidDataException error = new($"The item list {fileName} has dropped objects and was not written over its old file.");
                FileBoundary.RecordRefusedWrite(fileName, profile: GameProfile.ItemList, error);
                LegacyApplication.ShowMessage(error.Message);
                continue;
            }

            itemLibrary.SaveToFile($"{GetEngine().StartupDirectory}User\\{fileName}");
        }
    }

    // Army.PAS:5043
    public int IndexOfLibraryName(string name)
    {
        int result = Libraries.Count;
        while (result != 0)
        {
            result -= 1;
            if (CompareText(name, Libraries.GetChild<ItemLibrary>(result).Name) == 0)
            {
                return result;
            }
        }

        return -1;
    }

    // Army.PAS:5054
    public int IndexOfLibrary(ItemLibrary itemLibrary) => Libraries.IndexOfChild(itemLibrary);

    // Army.PAS:5059
    public Item? FindItem(string libraryName, int libraryId) => FindItem(new ItemKindKey(libraryName, LibraryId: libraryId));

    // The name half selects the library through the case-insensitive name index. Inside that library
    // the template is matched by LibraryId alone, because the name stored on a template is not kept
    // equal to the name of the library that holds it.
    public Item? FindItem(ItemKindKey kindKey)
    {
        int index = IndexOfLibraryName(kindKey.LibraryName);
        return index != -1 ? Libraries.GetChild<ItemLibrary>(index).FindLibraryId(kindKey.LibraryId) : null;
    }

    // Army.PAS:5068
    public ItemLibrary? CreateLibrary(string name)
    {
        string libraryName = name;
        // { Original retains the period when stripping the extension. }
        if (Pos(".", haystack: libraryName) != 0)
        {
            libraryName = DelphiStrings.Copy(libraryName, index: 1, count: Pos(".", haystack: libraryName));
        }

        ItemLibrary result;
        if (!IsEmpty(libraryName) && IndexOfLibraryName(libraryName) == -1)
        {
            result = new ItemLibrary(Libraries)
            {
                Name = libraryName
            };
            // The shipped game creates and deletes a library in Release. This method creates in Release. DeleteLibrary still deletes under User. Nothing calls it, and the port does not delete a file of the installed game.
            result.SaveToFile($"{GetEngine().StartupDirectory}Release\\{libraryName}{FileBoundary.WriteExtension(DocumentKind.ItemList)}");
        }
        else
        {
            return null;
        }

        return result;
    }

    // Army.PAS:5084
    public void DeleteLibrary(int index)
    {
        if (index < Libraries.Count && index > 0)
        {
            string name = this[index].GetName();
            // The list goes in both forms, so an original of the same name does not return.
            _ = RtlHost.Files.DeleteFile($"{GetEngine().StartupDirectory}User\\{name}{DocumentKind.ItemList.OriginalExtension}");
            _ = RtlHost.Files.DeleteFile($"{GetEngine().StartupDirectory}User\\{name}{DocumentKind.ItemList.OwnExtension}");
            this[index].Dispose();
        }
    }
}
