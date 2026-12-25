using System.Text;
using Aow.Formats.Original;
using Aow.Formats.Schema;

namespace Aow.Formats.Tests;

public sealed class OriginalWidthTests
{
    private const string SchemaText = """
        {"version": 11, "classes": [
          {"name": "TTest", "id": 1, "engines": ["game"], "properties": [
            {"name": "Value", "id": 1, "codec": "u8"}
          ]}
        ]}
        """;

    [Fact]
    public void AnOutOfRangeValueRefusesAndAProbeRecordsIt()
    {
        FormatSchema schema = FormatSchema.Load(Encoding.UTF8.GetBytes(SchemaText), file: "width.json");
        SchemaProperty property = schema.Get("TTest").PropertyByName("Value")!;
        EncodeContext strict = Context(schema, probe: false);
        ConversionException error = Assert.Throws<ConversionException>(() => OriginalWidth.Require(strict, property, path: DocumentNodePath.Root, value: 256, width: 1, signed: false));
        Assert.Equal(Codes.Unrepresentable, error.Diagnostic.Code);
        Assert.Equal("256", error.Diagnostic.Value);
        Assert.Contains("TTest.Value", error.Diagnostic.Message, comparisonType: StringComparison.Ordinal);

        EncodeContext probe = Context(schema, probe: true);
        long stored = OriginalWidth.Require(probe, property, path: DocumentNodePath.Root, value: 256, width: 1, signed: false);
        Assert.Equal(0, stored);
        Assert.Equal(Codes.Unrepresentable, probe.FirstRefusal?.Diagnostic.Code);
    }

    [Fact]
    public void OnlyTheGateSwitchKeepsTheOriginalLowBits()
    {
        FormatSchema schema = FormatSchema.Load(Encoding.UTF8.GetBytes(SchemaText), file: "width.json");
        SchemaProperty property = schema.Get("TTest").PropertyByName("Value")!;
        Environment.SetEnvironmentVariable(GateSwitches.EmulateOriginalBugsVariable, value: "1");
        GateSwitches.Enter("OriginalWidthTests", arguments: []);
        try
        {
            EncodeContext context = Context(schema, probe: false);
            Assert.Equal(0, OriginalWidth.Require(context, property, path: DocumentNodePath.Root, value: 256, width: 1, signed: false));
        }
        finally
        {
            Environment.SetEnvironmentVariable(GateSwitches.EmulateOriginalBugsVariable, value: null);
            GateSwitches.Enter("OriginalWidthTests", arguments: []);
        }
    }

    private static EncodeContext Context(FormatSchema schema, bool probe)
        => new(schema, engine: "game", profile: "game", file: null, limits: FormatLimits.Default, probe: probe);
}
