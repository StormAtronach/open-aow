using Aow.Formats;
using Aow.Formats.Json;

namespace Aow.Game.Tests;

public sealed class HostilePreflightTests
{
    [Fact]
    public void AnUnexpectedPreflightFailureIsAFileRefusalWithTheOriginalExceptionInTheLog()
    {
        WarningLogger logger = new();
        using IDisposable isolation = logger.Isolate();
        GameFileResult result = GameBoundary.PrepareLoad(Document(), fileName: "broken.asg", use: GameProfile.WorldMap, validators: [new ThrowingValidator(new IndexOutOfRangeException("decoder slip"))]);
        Assert.False(result.Succeeded);
        Assert.Equal(Codes.Corrupt, result.Report.Error!.Code);
        Assert.Equal("broken.asg", result.Report.Error.File);
        Assert.Contains("decoder slip", result.Report.Error.Message, comparisonType: StringComparison.Ordinal);
        Assert.Contains(logger.Texts, text => text.Contains("preflight of broken.asg", comparisonType: StringComparison.Ordinal));
        Assert.Contains(logger.Errors, error => error is IndexOutOfRangeException { Message: "decoder slip" });
    }

    [Fact]
    public void OutOfMemoryIsNotHiddenByThePreflightBoundary()
    {
        WarningLogger logger = new();
        using IDisposable isolation = logger.Isolate();
        _ = Assert.Throws<OutOfMemoryException>(() => GameBoundary.PrepareLoad(Document(), fileName: "broken.asg", use: GameProfile.WorldMap, validators: [new ThrowingValidator(new OutOfMemoryException("allocation failed"))]));
    }

    private static byte[] Document() => GameFiles.Write(new JsonObject()
        .Add("$format", new JsonString(OwnFormat.FormatName))
        .Add("$version", new JsonInteger(OwnFormat.CurrentVersion))
        .Add("$kind", new JsonString("save"))
        .Add("$container", new JsonObject().Add("profile", new JsonString("world-hsm")).Add("compression", new JsonString("none")))
        .Add("root", new JsonObject().Add("$class", new JsonString("StrategicMap"))));

    private sealed class ThrowingValidator(Exception error) : IDocumentValidator
    {
        public string Name => "throwing-test-validator";

        public IEnumerable<FormatDiagnostic> Validate(ValidationContext context) => throw error;
    }
}
