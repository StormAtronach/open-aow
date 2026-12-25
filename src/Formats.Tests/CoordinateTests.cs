using Aow.Formats.Json;
using Aow.Formats.Original;
using Aow.Formats.Schema;
using Aow.Formats.Tree;

namespace Aow.Formats.Tests;

/// <summary>
/// A map position is one document member, [x, y] with a level, and up to three original image entries.
/// Width 1 maps logical -1 to stored 255. Width 4 refuses a value
/// outside -128 to 127 and names the component.
/// </summary>
public sealed class CoordinateTests : FormatsTest
{
    private const string SampleSchema = """
        {"version": 6, "classes": [
          {"name": "Marker", "id": 1, "engines": ["game"], "properties": [
            {"name": "Location", "id": 5, "codec": "coordinate", "width": 1, "parts": [
              {"name": "X", "id": 5}, {"name": "Y", "id": 6}, {"name": "MapLevel", "id": 7}]}
          ]},
          {"name": "Spot", "id": 2, "engines": ["game"], "properties": [
            {"name": "Location", "id": 10, "codec": "coordinate", "width": 4, "parts": [
              {"name": "X", "id": 10}, {"name": "Y", "id": 11}, {"name": "MapLevel", "id": 12}]}
          ]}
        ]}
        """;

    private static FormatSchema Sample { get; } = FormatSchema.Load(System.Text.Encoding.UTF8.GetBytes(SampleSchema), file: "coordinate.json");

    [Fact]
    public void AnEmptyCoordinateIsTheCorner()
    {
        ObjectNode node = new(null, slot: null);
        node.Add("Location", new RecordNode());
        JsonObject document = WriteDocument("Marker", node);
        Assert.Equal("""{"Location":[0,0,"Surface"]}""", Compact(document));
        Assert.Null(ReadDocument("Marker", json: """{"Location":[0,0]}""").Find("Location"));
        ObjectNode read = ReadImage("Marker", image: WriteImage("Marker", node));
        Assert.Null(read.Find("Location"));
    }

    [Fact]
    public void APresentZeroIsKeptAndAnAbsentComponentStaysAbsent()
    {
        RecordNode location = new();
        location.Add("X", new IntegerNode(1, signed: true, value: 0, mapping: IntegerMapping.TwosComplement));
        location.Add("MapLevel", new IntegerNode(1, signed: true, value: 2, mapping: IntegerMapping.TwosComplement));
        ObjectNode node = new(null, slot: null);
        node.Add("Location", location);

        JsonObject document = WriteDocument("Marker", node);
        Assert.Equal("""{"Location":[0,0,"Depths"],"$original":{"Location":{"X":0,"MapLevel":2}}}""", Compact(document));

        foreach (ObjectNode source in (ObjectNode[])[ReadImage("Marker", image: WriteImage("Marker", node)), ReadDocument("Marker", json: Compact(document))])
        {
            RecordNode read = (RecordNode)source.Find("Location")!;
            Assert.Equal(0L, ((IntegerNode)read.Find("X")!).Value);
            Assert.Null(read.Find("Y"));
            Assert.Equal(2L, ((IntegerNode)read.Find("MapLevel")!).Value);
        }

        // The residue of a place that a person moved is left.
        RecordNode moved = (RecordNode)ReadDocument("Marker", json: """{"Location":[4,0,"Depths"],"$original":{"Location":{"X":0,"MapLevel":2}}}""").Find("Location")!;
        Assert.Equal(["X", "MapLevel"], moved.Members.Select(static member => member.Name));
        Assert.Equal(4L, ((IntegerNode)moved.Find("X")!).Value);
    }

    [Fact]
    public void ALogicalMinusOneRoundTripsThroughStored255()
    {
        RecordNode location = new();
        location.Add("X", new IntegerNode(1, signed: true, value: -1, mapping: IntegerMapping.TwosComplement));
        location.Add("Y", new IntegerNode(1, signed: true, value: -1, mapping: IntegerMapping.TwosComplement));
        ObjectNode node = new(null, slot: null);
        node.Add("Location", location);

        // -1, -1 on the first level names no cell and is not the usual form of no place.
        Assert.Equal("""{"$original":{"Location":{"X":-1,"Y":-1}}}""", Compact(WriteDocument("Marker", node)));
        location.Add("MapLevel", new IntegerNode(1, signed: true, value: -1, mapping: IntegerMapping.TwosComplement));
        Assert.Equal("{}", Compact(WriteDocument("Marker", node)));
        RecordNode none = (RecordNode)ReadDocument("Marker", json: "{}").Find("Location")!;
        Assert.Equal([-1L, -1L, -1L], none.Members.Select(static member => ((IntegerNode)member.Value).Value));

        RecordNode read = (RecordNode)ReadImage("Marker", image: WriteImage("Marker", node)).Find("Location")!;
        Assert.Equal(-1L, ((IntegerNode)read.Find("X")!).Value);
        Assert.Equal(-1L, ((IntegerNode)read.Find("Y")!).Value);
    }

    [Fact]
    public void AWideCoordinateRefusesAValueOutsideTheMapRange()
    {
        RecordNode location = new();
        location.Add("X", new IntegerNode(4, signed: true, value: 200));
        ObjectNode node = new(null, slot: null);
        node.Add("Location", location);

        ConversionException written = Assert.Throws<ConversionException>(() => WriteDocument("Spot", node));
        Assert.Equal(Codes.Range, written.Diagnostic.Code);
        Assert.Equal("root.Location.X", written.Diagnostic.Path);

        ConversionException image = Assert.Throws<ConversionException>(() => WriteImage("Spot", node));
        Assert.Equal(Codes.Unrepresentable, image.Diagnostic.Code);
        Assert.Equal("root.Location.X", image.Diagnostic.Path);

        ConversionException document = Assert.Throws<ConversionException>(() => ReadDocument("Spot", json: """{"Location":[0,128]}"""));
        Assert.Equal(Codes.Range, document.Diagnostic.Code);
        Assert.Equal("root.Location.Y", document.Diagnostic.Path);

        byte[] stored = WriteImage("Spot", node: Spot(x: 127));
        int at = IndexOf(stored, pattern: [0x7F, 0, 0, 0]);
        stored[at] = 200;
        ConversionException read = Assert.Throws<ConversionException>(() => ReadImage("Spot", image: stored));
        Assert.Equal(Codes.Range, read.Diagnostic.Code);
        Assert.Equal("root.Location.X", read.Diagnostic.Path);
    }

    [Fact]
    public void ANarrowCoordinateRefusesAValueOutsideTheMapRange()
    {
        ConversionException document = Assert.Throws<ConversionException>(() => ReadDocument("Marker", json: """{"Location":[300,5]}"""));
        Assert.Equal(Codes.Range, document.Diagnostic.Code);
        Assert.Equal("root.Location.X", document.Diagnostic.Path);
        Assert.Equal("300", document.Diagnostic.Value);
    }

    private static string Compact(JsonValue value) => JsonWriter.ToMinimalText(value);

    private static ObjectNode Spot(int x)
    {
        RecordNode location = new();
        location.Add("X", new IntegerNode(4, signed: true, value: x));
        ObjectNode node = new(null, slot: null);
        node.Add("Location", location);
        return node;
    }

    private static JsonObject WriteDocument(string className, ObjectNode node)
        => DocumentBackend.Write(node, classValue: Sample.Get(className), schema: Sample, engine: "game");

    private static ObjectNode ReadDocument(string className, string json)
        => DocumentBackend.Read((JsonObject)JsonReader.Parse(System.Text.Encoding.UTF8.GetBytes(json), file: "coordinate.json"), classValue: Sample.Get(className), schema: Sample, engine: "game");

    private static byte[] WriteImage(string className, ObjectNode node)
        => OriginalBackend.Write(node, classValue: Sample.Get(className), schema: Sample, engine: "game");

    private static ObjectNode ReadImage(string className, byte[] image)
        => OriginalBackend.Read(image, classValue: Sample.Get(className), schema: Sample, engine: "game");

    private static int IndexOf(byte[] image, byte[] pattern)
    {
        int found = -1;
        for (int i = 0; i <= image.Length - pattern.Length; i++)
        {
            bool match = true;
            for (int j = 0; j < pattern.Length; j++)
            {
                if (image[i + j] != pattern[j])
                {
                    match = false;
                    break;
                }
            }

            if (!match)
            {
                continue;
            }

            if (found >= 0)
            {
                throw new InvalidOperationException("The stored 127 is not unique.");
            }

            found = i;
        }
        return found < 0 ? throw new InvalidOperationException("The stored 127 is absent.") : found;
    }
}
