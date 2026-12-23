#nullable disable warnings
// Translated from AoWE.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Draw.Images;

using Aow.Game.Magic.Abilities;

using Aow.Game.Units;

using Aow.Rtl;

using static Aow.Rtl.DelphiStrings;

namespace Aow.Game.Session;

// { Interface declaration run owned by P1. }
// face library, city library, library name, name, race name, description, alignments,
// references, units, hero unit, special units, hero names
public sealed class RaceResource(CustomNode owner) : EngineResource(owner), IEngineAttachment
{

    public new const int ClassId = 131_585;
    private CustomImageLibrary? _faceLibrary;

    // The activation of the race links it and Dispose releases it. A race that names no library has
    // none, and a reader that runs for one asks ImageLibraryOrNull.
    [AllowNull]
    public CustomImageLibrary ImageLibrary { get => field!; private set; }
    public CustomImageLibrary? ImageLibraryOrNull => ImageLibrary;

    private string _imageLibraryName = "";
    private string _name = "";

    public string RaceName { get; private set; } = "";

    private string _description = "";

    public Alignments Alignments { get; private set; }

    private int _references;

    public UnitIndexList UnitIndexes { get; } = new();

    private int _heroUnitIndex;

    public UnitIndexList SpecialUnitIndexes { get; } = new();

    private readonly DelphiStringList _heroNames = [];

    // PlayerC.PAS:1740
    public override void Dispose()
    {
        ReleaseImageLibrary();
        base.Dispose();
    }

    // PlayerC.PAS:1861
    // A load and a save store the image library name. Only the translate stream sets the text-only
    // mode.
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        _name = persister.String("Name", value: _name);
        RaceName = persister.String("RaceName", value: RaceName);
        _description = persister.String("Description", value: _description);
        // The original ReadWrite leaves out the image library name under text only (the translate
        // stream).
        if (!persister.Translating())
        {
            _imageLibraryName = persister.String("ImageLibraryName", value: _imageLibraryName);
        }

        Alignments = persister.Set("Alignments", value: Alignments);
        persister.UnitIndexList(name: "UnitIndexes", list: UnitIndexes);
        persister.UnitIndexList(name: "SpecialUnitIndexes", list: SpecialUnitIndexes);
        _heroUnitIndex = persister.Int32("HeroUnitIndex", value: _heroUnitIndex);
        persister.Lines(name: "HeroNames", lines: _heroNames);
    }

    // PlayerC.PAS:1798
    public override int AddRef()
    {
        if (_references == 0)
        {
            LinkToImageLibrary();
        }

        _references += 1;
        return _references;
    }

    // PlayerC.PAS:1805
    public override int Release()
    {
        _references -= 1;
        if (_references == 0)
        {
            ReleaseImageLibrary();
        }

        return _references;
    }

    // PlayerC.PAS:1855
    public void AttachToEngineAfterChildren(GameEngine engine) => UnitIndexes.VerifyUnits(true);

    // PlayerC.PAS:1818
    public LibraryImage? GetCellImage()
    {
        _ = AddRef();
        LibraryImage? result = null;
        if (ImageLibraryOrNull is not null)
        {
            int index = 0;
            while (index < ImageLibrary.Count && result is null)
            {
                result = ImageLibrary[index];
                index += 1;
            }
        }

        _ = Release();
        return result;
    }

    // PlayerC.PAS:1836
    public void SetCellImage(LibraryImage image)
    {
    }

    // PlayerC.PAS:1752
    public LibraryImage? GetFace()
    {
        _ = AddRef();
        CustomImageLibrary? library = _faceLibrary;
        LibraryImage? result = library?.GetSafe(RaceIndex);

        _ = Release();
        return result;
    }

    // PlayerC.PAS:1763
    public int RaceIndex => EditIndex;

    // PlayerC.PAS:1766
    public void LinkToImageLibrary()
    {
        if (ImageLibraryOrNull is null)
        {
            if (!IsEmpty(_imageLibraryName))
            {
                ImageLibrary = GetEngine().GamePack.ImageLibraryManager.LinkToImageLibrary(ImageLibraryManagerCategories.Disk, fileName: _imageLibraryName);
            }

            _faceLibrary = GetEngine().GamePack.ImageLibraryManager.LinkToImageLibrary(ImageLibraryManagerCategories.Disk, fileName: "FACES\\R_FACES.ILB");
        }
    }

    // PlayerC.PAS:1776
    public void ReleaseImageLibrary()
    {
        // { Original leaves the face library linked when the city library is nil. }
        if (ImageLibraryOrNull is not null)
        {
            if (!IsEmpty(_imageLibraryName))
            {
                GetEngine().GamePack.ImageLibraryManager.ReleaseImageLibrary(ImageLibraryManagerCategories.Disk, fileName: _imageLibraryName);
            }

            GetEngine().GamePack.ImageLibraryManager.ReleaseImageLibrary(ImageLibraryManagerCategories.Disk, fileName: "FACES\\R_FACES.ILB");
            _faceLibrary = null;
            ImageLibrary = null;
        }
    }

    // PlayerC.PAS:1788
    public void SetImageLibraryName(string imageLibraryName)
    {
        if (imageLibraryName != _imageLibraryName)
        {
            ReleaseImageLibrary();
            _imageLibraryName = imageLibraryName;
            if (_references != 0)
            {
                LinkToImageLibrary();
            }
        }
    }

    // PlayerC.PAS:1839
    public LibraryImage? GetCityImage(int citySize, int terrainNumber, int mapLevel)
    {
        // PlayerC.PAS:1839 probes both slots with ImageExist and returns nil when both are empty.
        // City.pas:1914 draws the structure image in that case, and that later read records a miss.
        CustomImageLibrary? library = ImageLibraryOrNull;
        int index = terrainNumber == 5 ? citySize + 60 - 1 : (terrainNumber * 10) + 70 + (citySize - 1);
        LibraryImage? result = library.GetSafe(index);
        if (result is not null)
        {
            return result;
        }

        index = mapLevel == 0 ? citySize + 50 - 1 : citySize + 60 - 1;
        return library.GetSafe(index);
    }

    // PlayerC.PAS:1875
    public Alignment Alignment => Alignments == AlignmentTables.PureGoodAlignments
        ? Alignment.PureGood
        : Alignments == AlignmentTables.GoodAlignments
        ? Alignment.Good
        : Alignments == AlignmentTables.NeutralAlignments
            ? Alignment.Neutral
            : Alignments == AlignmentTables.EvilAlignments
                ? Alignment.Evil
                : Alignments == AlignmentTables.PureEvilAlignments
                    ? Alignment.PureEvil
                    : Alignments == s_pureNeutralAlignments ? Alignment.PureNeutral : Alignment.Unaligned;

    // PlayerC.PAS:1815
    public override string ResourceEditName() => "Race";

    private static readonly Alignments s_pureNeutralAlignments = Alignments.Neutral | Alignments.Unaligned;

}
