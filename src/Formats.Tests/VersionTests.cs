using System.Text;
using Aow.Formats.Json;

namespace Aow.Formats.Tests;

/// <summary>
/// Own formats are not stable yet (own-formats.md 2.6): only the current version reads. A document
/// of another version fails with both numbers, and an older one says where the file comes from.
/// </summary>
public sealed class VersionTests : FormatsTest
{
    private static byte[] HeroList(long version) => JsonWriter.ToUtf8(new JsonObject()
        .Add("$format", new JsonString(OwnFormat.FormatName))
        .Add("$version", new JsonInteger(version))
        .Add("$kind", new JsonString("hero-list"))
        .Add("$container", new JsonObject().Add("profile", new JsonString("hero-list")).Add("compression", new JsonString("none")))
        .Add("root", new JsonObject().Add("LibraryName", new JsonString("Current"))));

    [Fact]
    public void TheCurrentVersionReads()
    {
        ReadResult read = GameFiles.Read(HeroList(OwnFormat.CurrentVersion), fileName: "current.json");
        Assert.Equal(OwnFormat.CurrentVersion, read.DeclaredVersion);
        Assert.Equal("Current", ((JsonString)((JsonObject)read.Document["root"]!)["LibraryName"]!).Value);
    }

    [Fact]
    public void ANewerVersionFailsWithBothNumbers()
    {
        ConversionException error = Assert.Throws<ConversionException>(() => GameFiles.Read(HeroList(OwnFormat.CurrentVersion + 1), fileName: "new.json"));
        Assert.Equal(Codes.Version, error.Diagnostic.Code);
        Assert.Contains($"version {OwnFormat.CurrentVersion + 1}, newer than the supported version {OwnFormat.CurrentVersion}", error.Diagnostic.Message);
        Assert.Equal("$version", error.Diagnostic.Path);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(OwnFormat.CurrentVersion - 1)]
    public void AnOlderVersionFailsWithBothNumbers(long version)
    {
        ConversionException error = Assert.Throws<ConversionException>(() => GameFiles.Read(HeroList(version), fileName: "old.json"));
        Assert.Equal(Codes.Version, error.Diagnostic.Code);
        Assert.Contains($"version {version}, older than the supported version {OwnFormat.CurrentVersion}.", error.Diagnostic.Message);
        Assert.Equal(DetectedFormat.UnsupportedVersion, GameFiles.Classify(HeroList(version), extension: ".ahl").Format);
    }

    // The game writes the saves, and a save has no original file. A list comes from the game or
    // from a conversion. The other kinds, and a document without a kind, come from a conversion.
    [Theory]
    [InlineData("save", true, false)]
    [InlineData("campaign-save", true, false)]
    [InlineData("hero-list", true, true)]
    [InlineData("item-list", true, true)]
    [InlineData("map", false, true)]
    [InlineData("campaign-map", false, true)]
    [InlineData("campaign", false, true)]
    [InlineData("scenario-set", false, true)]
    [InlineData("other", false, true)]
    public void AnOlderVersionSaysWhereTheFileComesFrom(string kind, bool fromTheGame, bool fromAnOriginal)
    {
        byte[] document = Encoding.UTF8.GetBytes($$"""{"$format":"OpenAoW","$version":{{OwnFormat.CurrentVersion - 1}},"$kind":"{{kind}}"}""");
        string message = Assert.Throws<ConversionException>(() => GameFiles.Read(document)).Diagnostic.Message;
        Assert.Equal(fromTheGame, actual: message.Contains("An older version of the game wrote this file", comparisonType: StringComparison.Ordinal));
        Assert.Equal(fromAnOriginal, actual: message.Contains("original file", comparisonType: StringComparison.Ordinal));
    }
}
