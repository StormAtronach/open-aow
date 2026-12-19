using System.Text;
using Aow.Formats;
using Aow.Game.Saves;
using Aow.Game.UI.Dialogs;
using Aow.Platform;

namespace Aow.Game.Tests;

/// <summary>
/// The names of the game's files (own-formats.md 2.9 and 4.2): writes take the own extension and
/// leave an original of the same name untouched, a derived name opens its own sibling first and
/// falls back to the original name, content decides the format, and listings show both forms.
/// </summary>
// The file service and the file log are process globals, so the case runs in the engine collection.
[Collection("Engine")]
public sealed class OwnExtensionNameTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"open-aow-names-{Guid.NewGuid():N}");
    private readonly IFileSystem _previous = RtlHost.Files;
    private readonly Action<FileLogRecord>? _previousLog = FileBoundary.Log;
    private readonly bool _previousOwn = RtlHost.WritesOwnExtensions;
    private readonly List<FileLogRecord> _log = [];
    private readonly ConstructionUndo _undo = new();

    // The shipped hosts write own extensions.
    public OwnExtensionNameTests()
        : this(static _ => { })
    {
    }

    // The step runs at each point of construction that can throw, so a fact can throw there.
    // Each write records its undo at once, and the previews clear after the last point that
    // can throw.
    internal OwnExtensionNameTests(Action<string> step)
    {
        try
        {
            RtlHost.WritesOwnExtensions = true;
            _undo.Keep(() => RtlHost.WritesOwnExtensions = _previousOwn);
            step("own extensions");
            _undo.Keep(DeleteDirectory);
            foreach (string? name in new[] { "Save", "User", "EmailIn" })
            {
                _ = Directory.CreateDirectory(Path.Combine(_directory, "root", name));
            }

            _ = Directory.CreateDirectory(Path.Combine(_directory, "user"));
            step("directories");
            Install();
            _undo.Keep(() => RtlHost.Files = _previous);
            step("install");
            FileBoundary.Log = _log.Add;
            _undo.Keep(() => FileBoundary.Log = _previousLog);
            step("log");
        }
        catch
        {
            ConstructionUndo.Call(_undo.Dispose);
            throw;
        }

        FileBoundary.Previews.Clear();
    }

    // A throw at any point of construction leaves the file service, the own extension switch,
    // the file log, the previews and the temporary directory as they were.
    [Theory]
    [InlineData("own extensions")]
    [InlineData("directories")]
    [InlineData("install")]
    [InlineData("log")]
    public void AThrowInConstructionRestoresTheFileState(string failingStep)
    {
        IFileSystem files = RtlHost.Files;
        Action<FileLogRecord>? log = FileBoundary.Log;
        bool own = RtlHost.WritesOwnExtensions;
        int previewCount = FileBoundary.Previews.Count;
        RtlHost.WritesOwnExtensions = false;
        try
        {
            _ = Assert.Throws<InvalidOperationException>(() => new OwnExtensionNameTests(step =>
            {
                if (step == failingStep)
                {
                    throw new InvalidOperationException("Construction fails at " + step + ".");
                }
            }));
            Assert.Same(files, RtlHost.Files);
            Assert.Same(log, FileBoundary.Log);
            Assert.False(RtlHost.WritesOwnExtensions);
            Assert.Equal(previewCount, FileBoundary.Previews.Count);
        }
        finally
        {
            RtlHost.WritesOwnExtensions = own;
        }
    }

    public void Dispose()
    {
        try
        {
            _undo.Dispose();
        }
        finally
        {
            FileBoundary.Previews.Clear();
        }
    }

    private void DeleteDirectory()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    // The layered file service caches its listings, so a case installs it again after it writes
    // files behind its back.
    private void Install() => RtlHost.Files = new LayeredFileSystem(Path.Combine(_directory, "root"), userDirectory: Path.Combine(_directory, "user"));

    private string Root(string relative) => Path.Combine(_directory, "root", relative.Replace('\\', Path.DirectorySeparatorChar));

    private static byte[] HeroList(string name) => Encoding.UTF8.GetBytes(
        $"{{\"$format\": \"OpenAoW\", \"$version\": {OwnFormat.CurrentVersion}, \"$kind\": \"hero-list\", \"$container\": {{\"profile\": \"hero-list\", \"compression\": \"none\"}}, \"root\": {{\"LibraryName\": \"{name}\"}}}}");

    [Fact]
    public void AWriteTakesTheOwnExtension()
    {
        Assert.Equal(Root(@"Save\Foo.oasg"), FileBoundary.WriteName(Root(@"Save\Foo.asg")));
        Assert.Equal(Root(@"Save\Foo.oacg"), FileBoundary.WriteName(Root(@"Save\Foo.ACG")));
        Assert.Equal(Root(@"User\Heroes.oahl"), FileBoundary.WriteName(Root(@"User\Heroes.ahl")));
        Assert.Equal(Root(@"Save\Foo.oasg"), FileBoundary.WriteName(Root(@"Save\Foo.oasg")));
        Assert.Equal(Root(@"Save\notes.txt"), FileBoundary.WriteName(Root(@"Save\notes.txt")));
    }

    // The play-by-e-mail exchange keeps the original names under EmailIn and EmailOut.
    [Fact]
    public void AnEmailGameKeepsItsName()
    {
        Assert.Equal(Root(@"EmailIn\Duel.asg"), FileBoundary.WriteName(Root(@"EmailIn\Duel.asg")));
        Assert.Equal(Root(@"EmailOut\Duel.asg"), FileBoundary.WriteName(Root(@"EmailOut\Duel.asg")));
        Assert.True(FileBoundary.IsEmailExchange(Root(@"emailin\Duel.asg")));
        Assert.True(FileBoundary.IsEmailExchange(Root(@"EMAILOUT\Duel.asg")));
        Assert.False(FileBoundary.IsEmailExchange(Root(@"Save\Duel.asg")));
        // A relative name decides by the directory it is given, not the current one.
        Assert.Equal("Duel.asg", FileBoundary.WriteName("Duel.asg", directory: Root(@"EmailIn\")));
        Assert.Equal("Duel.asg", FileBoundary.WriteName("Duel.asg", directory: Root(@"EmailOut\")));
        Assert.Equal("Duel.oasg", FileBoundary.WriteName("Duel.asg", directory: Root(@"Save\")));
    }

    // The same name rule on the physical file system, where the expanded name
    // holds slashes on a non-Windows host. This test fails before the Delphi
    // form conversion in IsEmailExchange on Linux and passes after it on
    // every platform.
    [Fact]
    public void AnEmailGameKeepsItsNameOnAPhysicalFileSystem()
    {
        RtlHost.Files = new PhysicalFileSystem();
        try
        {
            Assert.Equal(Root(@"EmailIn\Duel.asg"), FileBoundary.WriteName(Root(@"EmailIn\Duel.asg")));
            Assert.Equal(Root(@"Save\Duel.oasg"), FileBoundary.WriteName(Root(@"Save\Duel.asg")));
        }
        finally
        {
            Install();
        }
    }

    [Fact]
    public void ADerivedNameOpensItsOwnSiblingFirst()
    {
        string original = Root(@"User\List.ahl");
        Assert.Equal(original, FileBoundary.ReadName(original));
        File.WriteAllBytes(original, bytes: HeroList("Original"));
        Install();
        Assert.Equal(original, FileBoundary.ReadName(original));
        File.WriteAllBytes(Root(@"User\List.oahl"), bytes: HeroList("Own"));
        Install();
        Assert.Equal(Root(@"User\List.oahl"), FileBoundary.ReadName(original));
        Assert.Equal(Root(@"User\notes.txt"), FileBoundary.ReadName(Root(@"User\notes.txt")));
    }

    // A derived own name whose file is gone opens the original sibling (a map name a host sent,
    // a scenario set name a save carries).
    [Fact]
    public void AMissingOwnNameOpensItsOriginalSibling()
    {
        string own = Root(@"User\Other.oahl");
        Assert.Equal(own, FileBoundary.ReadName(own));
        File.WriteAllBytes(Root(@"User\Other.ahl"), bytes: HeroList("Original"));
        Install();
        Assert.Equal(Root(@"User\Other.ahl"), FileBoundary.ReadName(own));
        File.WriteAllBytes(own, bytes: HeroList("Own"));
        Install();
        Assert.Equal(own, FileBoundary.ReadName(own));
    }

    // A list saved again by the port loads once, from its own document, and both forms list.
    [Fact]
    public void AListingShowsBothFormsAndPrefersTheOwnDocument()
    {
        File.WriteAllBytes(Root(@"User\A.ahl"), bytes: HeroList("A"));
        File.WriteAllBytes(Root(@"User\B.ahl"), bytes: HeroList("B"));
        File.WriteAllBytes(Root(@"User\B.oahl"), bytes: HeroList("B"));
        File.WriteAllBytes(Root(@"User\C.oahl"), bytes: HeroList("C"));
        File.WriteAllBytes(Root(@"User\D.ail"), bytes: HeroList("D"));
        Install();
        Assert.Equal(["A.ahl", "B.oahl", "C.oahl"], FileBoundary.FindDocuments(Root(@"User\"), kind: DocumentKind.HeroList));
    }

    // The original save, its own document under the original name and the own document beside it.
    [PlayedSaveFact]
    public void SavesLoadByContentAndTheDerivedNamePrefersTheOwnDocument()
    {
        byte[] original = File.ReadAllBytes(InstalledSave.Save);
        byte[] own = GameFiles.Write(GameFiles.Import(original, GameProfile.WorldMap.Profile, kind: "save", fileName: "After the Fall.asg").Document);
        File.WriteAllBytes(Root(@"Save\Original.asg"), bytes: original);
        File.WriteAllBytes(Root(@"Save\Json.asg"), bytes: own);
        Install();
        byte[]? fromOriginal = FileBoundary.Load(Root(@"Save\Original.asg"), profile: GameProfile.WorldMap);
        byte[]? fromJson = FileBoundary.Load(Root(@"Save\Json.asg"), profile: GameProfile.WorldMap);
        Assert.NotNull(fromOriginal);
        Assert.Equal(fromOriginal, fromJson);
        Assert.Equal([DetectedFormat.Original.ToString(), DetectedFormat.OwnJson.ToString()], _log.Select(r => r.Report.Format));

        File.WriteAllBytes(Root(@"Save\Original.oasg"), bytes: own);
        Install();
        string derived = FileBoundary.ReadName(Root(@"Save\Original.asg"));
        Assert.Equal(Root(@"Save\Original.oasg"), derived);
        Assert.Equal(fromOriginal, FileBoundary.Load(derived, profile: GameProfile.WorldMap));
        Assert.Equal(DetectedFormat.OwnJson.ToString(), _log[^1].Report.Format);
        Assert.Equal(original, File.ReadAllBytes(Root(@"Save\Original.asg")));
    }

    // The load and save dialogs list each family under both extensions (AoWFileDialog FindFiles).
    [Theory]
    [InlineData(0, false, ".asg", true)]
    [InlineData(0, false, ".oasg", true)]
    [InlineData(0, false, ".acg", true)]
    [InlineData(0, false, ".oacg", true)]
    [InlineData(1, false, ".oasg", true)]
    [InlineData(1, false, ".oacg", false)]
    [InlineData(1, true, ".oacg", true)]
    [InlineData(1, true, ".acg", true)]
    [InlineData(2, false, ".hsm", true)]
    [InlineData(2, false, ".ohsm", true)]
    [InlineData(2, false, ".oasg", true)]
    [InlineData(2, false, ".csm", false)]
    [InlineData(0, false, ".ohsm", false)]
    [InlineData(0, false, ".oahl", false)]
    public void TheDialogListsBothExtensions(int mode, bool campaign, string extension, bool listed)
        => Assert.Equal(listed, actual: FileDialogWindow.ListsFile(mode, campaign, extension));
}
