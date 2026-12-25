using Aow.Formats.Json;
using Aow.Formats.Original;
using Aow.Formats.Schema;
using Aow.Formats.Tree;

namespace Aow.Formats.Tests;

public sealed class SignedMappingTests
{
    [Fact]
    public void SignedByteAndWordMappingsRoundTripThroughBothBackends()
    {
        ObjectNode resource = new(className: null, slot: null);
        resource.Add("Attack", new IntegerNode(1, signed: true, value: -1, mapping: IntegerMapping.TwosComplement));
        resource.Add("TransportCapacity", new IntegerNode(1, signed: false, value: 255));
        JsonObject document = DocumentBackend.Write(resource, classValue: Schema("UnitResource"), schema: FormatSchema.Current, engine: "game");
        Assert.Equal(-1, ((JsonInteger)document["Attack"]!).Value);
        Assert.Equal(255, ((JsonInteger)document["TransportCapacity"]!).Value);
        Assert.Equal(-1, Integer(DocumentBackend.Read(document, classValue: Schema("UnitResource"), schema: FormatSchema.Current, engine: "game"), name: "Attack"));

        ObjectNode decoded = OriginalBackend.Read(OriginalBackend.Write(resource, classValue: Schema("UnitResource"), schema: FormatSchema.Current, engine: "game"), classValue: Schema("UnitResource"), schema: FormatSchema.Current, engine: "game");
        Assert.Equal(-1, Integer(decoded, name: "Attack"));
        Assert.Equal(255, Integer(decoded, name: "TransportCapacity"));

        ObjectNode unit = new(className: null, slot: null);
        unit.Add("UnitResourceIndex", new IntegerNode(2, signed: true, value: -1, mapping: IntegerMapping.TwosComplement));
        ObjectNode decodedUnit = OriginalBackend.Read(OriginalBackend.Write(unit, classValue: Schema("Unit"), schema: FormatSchema.Current, engine: "game"), classValue: Schema("Unit"), schema: FormatSchema.Current, engine: "game");
        Assert.Equal(-1, Integer(decodedUnit, name: "UnitResourceIndex"));
    }

    [Fact]
    public void PlainAbilityIdKeepsItsUnsignedWordMeaning()
    {
        ObjectNode duration = new(className: null, slot: null);
        duration.Add("AbilityId", new IntegerNode(2, signed: false, value: 65_535));
        JsonObject document = DocumentBackend.Write(duration, classValue: Schema("DurationAbilityData"), schema: FormatSchema.Current, engine: "game");
        Assert.Equal(65_535, ((JsonInteger)document["AbilityId"]!).Value);
        ObjectNode decoded = OriginalBackend.Read(OriginalBackend.Write(duration, classValue: Schema("DurationAbilityData"), schema: FormatSchema.Current, engine: "game"), classValue: Schema("DurationAbilityData"), schema: FormatSchema.Current, engine: "game");
        Assert.Equal(65_535, Integer(decoded, name: "AbilityId"));
    }

    [Fact]
    public void OwnNaturalWidthSurvivesAndOriginalExportRefusesIt()
    {
        ObjectNode unit = new(className: null, slot: null);
        unit.Add("UnitResourceIndex", new IntegerNode(2, signed: true, value: 40_000, mapping: IntegerMapping.TwosComplement));
        JsonObject document = DocumentBackend.Write(unit, classValue: Schema("Unit"), schema: FormatSchema.Current, engine: "game");
        Assert.Equal(40_000, ((JsonInteger)document["UnitResourceIndex"]!).Value);
        Assert.Equal(40_000, Integer(DocumentBackend.Read(document, classValue: Schema("Unit"), schema: FormatSchema.Current, engine: "game"), name: "UnitResourceIndex"));
        ConversionException error = Assert.Throws<ConversionException>(() => OriginalBackend.Write(unit, classValue: Schema("Unit"), schema: FormatSchema.Current, engine: "game"));
        Assert.Equal(Codes.Unrepresentable, error.Diagnostic.Code);
        Assert.Contains("UnitResourceIndex", error.Diagnostic.Path, comparisonType: StringComparison.Ordinal);

        ObjectNode level = new(className: null, slot: null);
        level.Add("Width", new IntegerNode(1, signed: false, value: 300));
        JsonObject levelDocument = DocumentBackend.Write(level, classValue: Schema("MapLevel"), schema: FormatSchema.Current, engine: "game");
        Assert.Equal(300, ((JsonInteger)levelDocument["Width"]!).Value);
        ConversionException widthError = Assert.Throws<ConversionException>(() => OriginalBackend.Write(level, classValue: Schema("MapLevel"), schema: FormatSchema.Current, engine: "game"));
        Assert.Equal(Codes.Unrepresentable, widthError.Diagnostic.Code);
    }

    [Fact]
    public void WidthOneCoordinatesUseTheirLogicalSignedValues()
    {
        RecordNode location = new();
        location.Add("X", new IntegerNode(1, signed: true, value: -1, mapping: IntegerMapping.TwosComplement));
        location.Add("Y", new IntegerNode(1, signed: true, value: -128, mapping: IntegerMapping.TwosComplement));
        location.Add("MapLevel", new IntegerNode(1, signed: true, value: 127, mapping: IntegerMapping.TwosComplement));
        ObjectNode army = new(className: null, slot: null);
        army.Add("Location", location);

        JsonObject document = DocumentBackend.Write(army, classValue: Schema("Army"), schema: FormatSchema.Current, engine: "game");
        JsonObject jsonLocation = (JsonObject)((JsonObject)document["$original"]!)["Location"]!;
        Assert.Equal(-1, ((JsonInteger)jsonLocation["X"]!).Value);
        Assert.Equal(-128, ((JsonInteger)jsonLocation["Y"]!).Value);
        ObjectNode own = DocumentBackend.Read(document, classValue: Schema("Army"), schema: FormatSchema.Current, engine: "game");
        Assert.Equal(-1, Integer((RecordNode)own.Find("Location")!, name: "X"));

        ObjectNode decoded = OriginalBackend.Read(OriginalBackend.Write(army, classValue: Schema("Army"), schema: FormatSchema.Current, engine: "game"), classValue: Schema("Army"), schema: FormatSchema.Current, engine: "game");
        RecordNode decodedLocation = (RecordNode)decoded.Find("Location")!;
        Assert.Equal(-1, Integer(decodedLocation, name: "X"));
        Assert.Equal(-128, Integer(decodedLocation, name: "Y"));
        Assert.Equal(127, Integer(decodedLocation, name: "MapLevel"));
    }

    private static SchemaClass Schema(string name) => FormatSchema.Current.Get(name);

    private static long Integer(ObjectNode node, string name) => ((IntegerNode)node.Find(name)!).Value;

    private static long Integer(RecordNode node, string name) => ((IntegerNode)node.Find(name)!).Value;
}
