using Aow.Engine;
using Aow.Formats;
using Aow.Game.Draw.Images;
using Aow.Game.Magic;
using Aow.Game.World;
using Aow.Game.World.Hexes;
using Aow.Game.World.Map;
using Aow.Game.World.Terrain;
using Aow.Platform;

namespace Aow.Game.Tests;

// Sprites that read ImageSequenceList say that the game set's resources of that class have image
// sequences. CombatHex, CombatRoad and SingleCombatHex also say that slot 0 holds one. The fixture
// engine starts on an empty set, so the check loads the installed Release.hss into a pack that
// engine owns.
[Collection("Engine")]
[EngineState]
public sealed class GameSetImageSequenceTests
{
    [InstalledFact(
        "Release/Release.hss",
        "Release/Ability.pfs",
        "Release/Unitres.pfs",
        "Release/Unitgfx.pfs",
        "Release/HERORES.PFS",
        "Release/ITEMGFX.PFS",
        "Release/FACERES.PFS",
        "Release/comb_res.pfs",
        "Release/Spells.pfs",
        "Release/TEXT.pfs")]
    public void ClaimedGameSetResourcesHaveImageSequences()
    {
        EngineClass[] enlisted = EnlistGameClasses();
        string userDirectory = Path.Combine(Path.GetTempPath(), "open-aow-n315d-set");
        _ = Directory.CreateDirectory(userDirectory);
        IFileSystem previousFiles = RtlHost.Files;
        string previousImages = ImageLibraries.BaseImageLibraryPath;
        GamePack original = EngineFixture.Engine.GamePack;
        GamePack? previousCurrent = GamePack.Current;
        GamePack loaded = GamePack.Create(EngineFixture.Engine, holder: EngineFixture.Engine);
        try
        {
            LayeredFileSystem files = new(InstalledSave.Root, userDirectory: userDirectory);
            _ = files.SetCurrentDirectory(InstalledSave.Root);
            RtlHost.Files = files;
            ImageLibraries.BaseImageLibraryPath = InstalledSave.Root + Path.DirectorySeparatorChar;
            EngineFixture.Engine.GamePack = loaded;
            GamePack.Current = loaded;
            EngineFixture.Engine.LoadHss(
                Path.Combine(InstalledSave.Root, "Release", "Release.hss"),
                edit: false,
                progress: null,
                profile: GameProfile.ScenarioSet);
            AssertClaim(loaded);
        }
        finally
        {
            EngineFixture.Engine.GamePack = original;
            GamePack.Current = previousCurrent;
            RtlHost.Files = previousFiles;
            ImageLibraries.BaseImageLibraryPath = previousImages;
            loaded.Dispose();
            EngineFixture.Engine.UnregisterEngineClasses(enlisted);
            Directory.Delete(userDirectory, recursive: true);
        }
    }

    private static void AssertClaim(GamePack pack)
    {
        List<MapObjectResource> resources = [];
        AddResources(resources, list: pack.MapObjectResourceList);
        AddResources(resources, list: pack.CombatResources);
        HashSet<ClaimedResourceClass> seen = [];
        List<string> failures = [];
        foreach (MapObjectResource resource in resources)
        {
            if (ClassOf(resource) is not ClaimedResourceClass resourceClass)
            {
                continue;
            }

            _ = seen.Add(resourceClass);
            if (resource.ImageSequenceList is null)
            {
                failures.Add($"{resourceClass} '{resource.Name}' id {resource.ResourceId} has no image sequence list");
                continue;
            }

            if (RequiresSlot0(resourceClass) && resource.ImageSequenceList.GetImageSequence(0) is null)
            {
                failures.Add($"{resourceClass} '{resource.Name}' id {resource.ResourceId} has no sequence in slot 0");
            }
        }

        foreach (ClaimedResourceClass resourceClass in Enum.GetValues<ClaimedResourceClass>())
        {
            if (!seen.Contains(resourceClass))
            {
                failures.Add($"{resourceClass} has no resource in the EngineFixture game pack");
            }
        }

        Assert.True(failures.Count == 0, userMessage: string.Join(separator: Environment.NewLine, values: failures));
    }

    // The fixture enlists the engine's start classes. A set load creates the rest from the game table.
    private static EngineClass[] EnlistGameClasses()
    {
        Dictionary<int, EngineClass?> table = EngineFixture.Engine.ClassTable;
        Dictionary<int, EngineClass> added = [];
        foreach (EngineClass engineClass in EngineClass.All)
        {
            if (engineClass.Type.Assembly != typeof(MapObjectResource).Assembly)
            {
                continue;
            }

            if (table.ContainsKey(engineClass.ClassId) || added.ContainsKey(engineClass.ClassId))
            {
                continue;
            }

            added[engineClass.ClassId] = engineClass;
        }

        EngineClass[] classes = [.. added.Values];
        EngineFixture.Engine.RegisterEngineClasses(classes);
        return classes;
    }

    // City walls and houses derive from the combat image library resource, so they come first.
    private static ClaimedResourceClass? ClassOf(MapObjectResource resource)
        => resource switch
        {
            CityWall.Resource => ClaimedResourceClass.CityWall,
            House.Resource => ClaimedResourceClass.House,
            CombatImageLibraryTerrainResource => ClaimedResourceClass.CombatImageLibraryTerrain,
            CombatObstacle.Resource => ClaimedResourceClass.CombatObstacle,
            Fire.Resource => ClaimedResourceClass.Fire,
            CombatTerrain.Resource => ClaimedResourceClass.CombatTerrain,
            CombatHex.Resource => ClaimedResourceClass.CombatHex,
            SingleCombatHex.Resource => ClaimedResourceClass.SingleCombatHex,
            CombatRoad.Resource => ClaimedResourceClass.CombatRoad,
            IsometricHexResource => ClaimedResourceClass.IsometricHex,
            _ => null,
        };

    private static bool RequiresSlot0(ClaimedResourceClass resourceClass)
        => resourceClass is ClaimedResourceClass.CombatHex
            or ClaimedResourceClass.CombatRoad
            or ClaimedResourceClass.SingleCombatHex;

    private static void AddResources(List<MapObjectResource> resources, MapObjectResourceList list)
    {
        foreach (CatalogSlot<MapObjectResource> row in CatalogSequence.Forward<MapObjectResource>(list))
        {
            resources.Add(row.Entry);
        }
    }

    private enum ClaimedResourceClass
    {
        CombatObstacle,
        CityWall,
        House,
        Fire,
        CombatImageLibraryTerrain,
        CombatTerrain,
        IsometricHex,
        CombatHex,
        SingleCombatHex,
        CombatRoad,
    }
}
