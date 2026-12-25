using Aow.Game.Draw.Images;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Second-engine pack ownership (issue 335, decision of 2026-11-24). Disposing a world object
// releases the image libraries of the pack its own engine owns, while the fixture's engine holds
// another pack. The libraries of that pack keep their reference counts.
[Collection("Engine")]
[EngineState]
public sealed class WorldPackOwnershipTests
{
    private const int ReferenceCount = 2;

    [Fact]
    public void FlagControlReleasesTheFlagsOfItsOwnPack()
    {
        (GamePack fixturePack, ImageLibraryManagerObject fixtureFlagsLibrary) = CreateFixturePack(fileName: "FLAGS.ILB");
        GameEngine otherEngine = CreateOtherEngine();
        GamePack otherPack = GamePack.Create(null, holder: otherEngine);
        Assert.NotNull(otherPack.ImageLibraryManager);
        ImageLibraryManagerObject otherFlagsLibrary = otherPack.ImageLibraryManager.DiskList.AddImageLibraryFile(fileName: "FLAGS.ILB");
        otherFlagsLibrary.RefCount = ReferenceCount;
        using IDisposable packScope = EngineFixture.UsePack(fixturePack);
        otherPack.FlagControl.Dispose();

        Assert.Equal(ReferenceCount, fixtureFlagsLibrary.RefCount);
        Assert.Equal(ReferenceCount - 1, otherFlagsLibrary.RefCount);
    }

    [Fact]
    public void DisposingAPackReleasesItsOwnFlagControlFlags()
    {
        (GamePack fixturePack, ImageLibraryManagerObject fixtureFlagsLibrary) = CreateFixturePack(fileName: "FLAGS.ILB");
        GameEngine otherEngine = CreateOtherEngine();
        GamePack otherPack = GamePack.Create(null, holder: otherEngine);
        Assert.NotNull(otherPack.ImageLibraryManager);
        ImageLibraryManagerObject otherFlagsLibrary = otherPack.ImageLibraryManager.DiskList.AddImageLibraryFile(fileName: "FLAGS.ILB");
        otherFlagsLibrary.RefCount = ReferenceCount;
        using IDisposable packScope = EngineFixture.UsePack(fixturePack);
        otherPack.Dispose();

        Assert.Equal(ReferenceCount, fixtureFlagsLibrary.RefCount);
        Assert.Equal(ReferenceCount - 1, otherFlagsLibrary.RefCount);
    }

    [Fact]
    public void FlagControlDoubleDisposeReleasesItsOwnFlagsOnce()
    {
        (GamePack fixturePack, ImageLibraryManagerObject fixtureFlagsLibrary) = CreateFixturePack(fileName: "FLAGS.ILB");
        GameEngine otherEngine = CreateOtherEngine();
        GamePack otherPack = GamePack.Create(null, holder: otherEngine);
        Assert.NotNull(otherPack.ImageLibraryManager);
        ImageLibraryManagerObject otherFlagsLibrary = otherPack.ImageLibraryManager.DiskList.AddImageLibraryFile(fileName: "FLAGS.ILB");
        otherFlagsLibrary.RefCount = ReferenceCount;
        using IDisposable packScope = EngineFixture.UsePack(fixturePack);
        otherPack.FlagControl.Dispose();
        otherPack.FlagControl.Dispose();

        Assert.Equal(ReferenceCount, fixtureFlagsLibrary.RefCount);
        Assert.Equal(ReferenceCount - 1, otherFlagsLibrary.RefCount);
    }

    [Fact]
    public void DetachedFlagControlDisposeReleasesNothing()
    {
        (GamePack fixturePack, ImageLibraryManagerObject fixtureFlagsLibrary) = CreateFixturePack(fileName: "FLAGS.ILB");
        GameEngine otherEngine = CreateOtherEngine();
        GamePack otherPack = GamePack.Create(null, holder: otherEngine);
        Assert.NotNull(otherPack.ImageLibraryManager);
        ImageLibraryManagerObject otherFlagsLibrary = otherPack.ImageLibraryManager.DiskList.AddImageLibraryFile(fileName: "FLAGS.ILB");
        otherFlagsLibrary.RefCount = ReferenceCount;
        otherPack.FlagControl.SetOwner(null);
        using IDisposable packScope = EngineFixture.UsePack(fixturePack);
        otherPack.FlagControl.Dispose();

        Assert.Equal(ReferenceCount, fixtureFlagsLibrary.RefCount);
        Assert.Equal(ReferenceCount, otherFlagsLibrary.RefCount);
    }

    [Theory]
    [InlineData("GENERAL.ILB")]
    [InlineData("CURSORS.ILB")]
    [InlineData("COMBAT.ILB")]
    public void StrategicMapReleasesTheLibrariesOfItsEnginesPack(string fileName)
    {
        (GamePack fixturePack, ImageLibraryManagerObject fixtureLibrary) = CreateFixturePack(fileName);
        GameEngine otherEngine = CreateOtherEngine();
        GamePack otherPack = GamePack.Create(null, holder: otherEngine);
        otherEngine.GamePack = otherPack;
        Assert.NotNull(otherPack.ImageLibraryManager);
        ImageLibraryManagerObject otherLibrary = otherPack.ImageLibraryManager.DiskList.AddImageLibraryFile(fileName);
        otherLibrary.RefCount = ReferenceCount;
        DisposeMapBesideFixturePack(new StrategicMap(null, holder: otherEngine), fixturePack: fixturePack);

        Assert.Equal(ReferenceCount, fixtureLibrary.RefCount);
        Assert.Equal(ReferenceCount - 1, otherLibrary.RefCount);
    }

    [Fact]
    public void StrategicMapOnAnEngineWithoutAPackReleasesNothing()
    {
        (GamePack fixturePack, ImageLibraryManagerObject fixtureLibrary) = CreateFixturePack(fileName: "GENERAL.ILB");
        GameEngine otherEngine = CreateOtherEngine();
        DisposeMapBesideFixturePack(new StrategicMap(null, holder: otherEngine), fixturePack: fixturePack);

        Assert.Equal(ReferenceCount, fixtureLibrary.RefCount);
    }

    private static (GamePack GamePack, ImageLibraryManagerObject Library) CreateFixturePack(string fileName)
    {
        ImageLibraryManager manager = new(null);
        ImageLibraryManagerObject library = manager.DiskList.AddImageLibraryFile(fileName);
        library.RefCount = ReferenceCount;
        return (EngineFixture.CreateGamePack(manager), library);
    }

    private static GameEngine CreateOtherEngine()
        => new(null) { Registry = EngineFixture.Engine.Registry, Dictionary = EngineFixture.Engine.Dictionary };

    private static void DisposeMapBesideFixturePack(StrategicMap map, GamePack fixturePack)
    {
        using IDisposable packScope = EngineFixture.UsePack(fixturePack);
        map.Dispose();
    }
}
