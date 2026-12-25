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

// SystemLibrary. Libraries
public sealed class HeroLibraryManager : EngineObject
{
    // Hero.PAS:2646
    public HeroLibraryManager(CustomNode? owner) : base(owner)
    {
        SystemLibrary = new HeroLibrary(null) { Holder = CreationHolder() };
        _libraries = new OwningNode(null) { Holder = CreationHolder() };
    }

    public HeroLibrary SystemLibrary { get; }

    private readonly OwningNode _libraries;
    private readonly List<HeroLibrary> _writeRefusals = [];

    // Hero.PAS:2653
    public override void Dispose()
    {
        _libraries.Dispose();
        SystemLibrary.Dispose();
        base.Dispose();
    }

    // Hero.PAS:2656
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
                GetEngine().ReadFromFile($"{directory}Heroes.PFS", SystemLibrary, progress: null);
            }
        }
        else
        {
            if (!GetEngine().WriteToFile($"{directory}Heroes.PFS", SystemLibrary, progress: null))
            {
                persister.Object("SystemLibrary", objectValue: SystemLibrary);
            }

            WriteUserLibraries();
        }
    }

    // Hero.PAS:2677
    public HeroLibrary this[int index] => _libraries.GetChildInRange<HeroLibrary>(index);

    // Hero.PAS:2680
    public int GetCount() => _libraries.GetCount();

    // Hero.PAS:2683
    public void ReadUserLibraries()
    {
        _libraries.Clear();
        _writeRefusals.Clear();
        _ = _libraries.AddChild(SystemLibrary);
        // Both extensions list, and a list present in both forms loads its own document once
        // (own-formats.md 4.2).
        foreach (string listed in FileBoundary.FindDocuments($"{GetEngine().StartupDirectory}User\\", kind: DocumentKind.HeroList))
        {
            HeroLibrary library = new(null) { Holder = CreationHolder() };
            string fileName = $"{GetEngine().StartupDirectory}User\\{listed}";
            try
            {
                List<DroppedObject> dropped = [];
                library.LoadFromFile(fileName, dropped);
                if (dropped.Count != 0)
                {
                    _writeRefusals.Add(library);
                    GetEngine().DeferUserMessage($"The hero list {listed} loaded without {dropped.Count} objects. Its file will not be written again.");
                }

                library.SetOwner(_libraries);
            }
            catch (GameFileErrorException error)
            {
                GetEngine().DeferUserMessage($"The hero list {listed} was not loaded: {error.Message}");
                library.Dispose();
            }
            catch
            {
                library.Dispose();
            }
        }
    }

    // Hero.PAS:2703
    public void WriteUserLibraries()
    {
        for (int i = 1, last = _libraries.GetCount() - 1; i <= last; i++)
        {
            HeroLibrary library = this[i];
            string name = library.GetName();
            string extension = FileBoundary.WriteExtension(DocumentKind.HeroList);
            string fileName = $"{name}{extension}";
            if (_writeRefusals.Contains(library))
            {
                InvalidDataException error = new($"The hero list {fileName} has dropped objects and was not written over its old file.");
                FileBoundary.RecordRefusedWrite(fileName, profile: GameProfile.HeroList, error);
                LegacyApplication.ShowMessage(error.Message);
                continue;
            }

            library.SaveToFile($"{GetEngine().StartupDirectory}User\\{fileName}");
        }
    }

    // Hero.PAS:2713
    public int IndexOfLibraryName(string name)
    {
        int result = _libraries.GetCount();
        while (result != 0)
        {
            result -= 1;
            if (CompareText(name, _libraries.GetChild<HeroLibrary>(result).LibraryName) == 0)
            {
                return result;
            }
        }

        return -1;
    }

    // Hero.PAS:2724
    public int IndexOfLibrary(HeroLibrary library) => _libraries.IndexOfChild(library);

    // Hero.PAS:2727
    public Hero? FindHero(string libraryName, int libraryId)
    {
        int index = IndexOfLibraryName(libraryName);
        return index != -1 ? _libraries.GetChild<HeroLibrary>(index).FindLibraryId(libraryId) : null;
    }

    // Hero.PAS:2735
    public HeroLibrary? CreateLibrary(string name)
    {
        string libraryName = name;
        // { Original retains the period when stripping the extension. }
        if (Pos(".", haystack: libraryName) != 0)
        {
            libraryName = DelphiStrings.Copy(libraryName, index: 1, count: Pos(".", haystack: libraryName));
        }

        HeroLibrary result;
        if (!IsEmpty(libraryName) && IndexOfLibraryName(libraryName) == -1)
        {
            result = new HeroLibrary(_libraries)
            {
                LibraryName = libraryName
            };
            result.SaveToFile($"{GetEngine().StartupDirectory}Release\\{libraryName}{FileBoundary.WriteExtension(DocumentKind.HeroList)}");
        }
        else
        {
            return null;
        }

        return result;
    }

    // Hero.PAS:2750
    public void DeleteLibrary(int index)
    {
        if (index < _libraries.GetCount() && index > 0)
        {
            string name = this[index].GetName();
            // The list goes in both forms, so an original of the same name does not return.
            _ = RtlHost.Files.DeleteFile($"{GetEngine().StartupDirectory}User\\{name}{DocumentKind.HeroList.OriginalExtension}");
            _ = RtlHost.Files.DeleteFile($"{GetEngine().StartupDirectory}User\\{name}{DocumentKind.HeroList.OwnExtension}");
            this[index].Dispose();
        }
    }
}
