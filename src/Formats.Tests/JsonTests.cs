using System.Text;
using Aow.Formats.Json;

namespace Aow.Formats.Tests;

public sealed class JsonTests : FormatsTest
{
    private static ConversionException Fails(string text)
        => Assert.Throws<ConversionException>(() => JsonReader.Parse(Encoding.UTF8.GetBytes(text), file: "t.json"));

    [Fact]
    public void ParsesMembersInOrderWithSpans()
    {
        JsonObject value = (JsonObject)JsonReader.Parse("{\n  \"b\": 1,\n  \"a\": [true, null, \"x\"]\n}");
        Assert.Equal(["b", "a"], value.Members.Select(m => m.Name));
        Assert.Equal(new TextSpan(9, Line: 2, Column: 8), value.Members[0].Value.Span);
        JsonArray array = (JsonArray)value["a"]!;
        Assert.Equal(3, array.Items.Count);
        Assert.Equal(3, array.Items[2].Span.Line);
        Assert.Equal(21, array.Items[2].Span.Column);
    }

    [Fact]
    public void AcceptsOneLeadingByteOrderMark()
    {
        byte[] bytes = [.. Encoding.UTF8.GetPreamble(), .. "{}"u8.ToArray()];
        _ = Assert.IsType<JsonObject>(JsonReader.Parse(bytes));
    }

    [Theory]
    [InlineData("{\"a\": 1,}", Codes.Syntax, 1, 9)]
    [InlineData("[1, 2,]", Codes.Syntax, 1, 7)]
    [InlineData("{\"a\": 1} x", Codes.Syntax, 1, 10)]
    [InlineData("{\"a\": 1 // c\n}", Codes.Syntax, 1, 9)]
    [InlineData("{\"a\": 1.}", Codes.Number, 1, 7)]
    [InlineData("{\"a\": 1e}", Codes.Number, 1, 7)]
    [InlineData("{\"a\": 1e+}", Codes.Number, 1, 7)]
    [InlineData("{\"a\": 99999999999999999999}", Codes.Range, 1, 7)]
    [InlineData("{\"a\": \"\\ud800\"}", Codes.Surrogate, 1, 7)]
    [InlineData("{\"a\": \"x\ty\"}", Codes.Syntax, 1, 9)]
    [InlineData("{\n  \"a\": 1,\n  \"a\": 2\n}", Codes.Duplicate, 3, 3)]
    [InlineData("{\"a\": tru}", Codes.Syntax, 1, 7)]
    [InlineData("{\"a\": 01}", Codes.Syntax, 1, 8)]
    public void RejectsInvalidInputWithLocation(string text, string code, int line, int column)
    {
        ConversionException error = Fails(text);
        Assert.Equal(code, error.Diagnostic.Code);
        Assert.Equal(line, error.Diagnostic.Span.Line);
        Assert.Equal(column, error.Diagnostic.Span.Column);
        Assert.Equal("t.json", error.Diagnostic.File);
    }

    // A number with a fraction or an exponent keeps its text. Only the codec of a single accepts it.
    [Theory]
    [InlineData("1.5")]
    [InlineData("-0.25")]
    [InlineData("1e3")]
    [InlineData("2.5E-7")]
    public void KeepsTheTextOfANumberWithAFraction(string text)
    {
        JsonObject value = (JsonObject)JsonReader.Parse($"{{\"a\": {text}}}");
        Assert.Equal(text, Assert.IsType<JsonNumber>(value["a"]).Text);
        Assert.Equal($"{{\n  \"a\": {text}\n}}\n", JsonWriter.ToText(value));
    }

    [Fact]
    public void DuplicateMemberNamesBothDeclarations()
    {
        ConversionException error = Fails("{\n  \"a\": 1,\n  \"a\": 2\n}");
        Assert.Contains("first at 2:3", error.Diagnostic.Message);
    }

    [Fact]
    public void RejectsInvalidUtf8WithByteOffset()
    {
        ConversionException error = Assert.Throws<ConversionException>(() => JsonReader.Parse([(byte)'{', 0xFF, (byte)'}']));
        Assert.Equal(Codes.Utf8, error.Diagnostic.Code);
        Assert.Equal(1, error.Diagnostic.Offset);
    }

    [Fact]
    public void LimitsAreLocated()
    {
        FormatLimits limits = new() { Depth = 2 };
        ConversionException error = Assert.Throws<ConversionException>(() => JsonReader.Parse("{\"a\": {\"b\": {}}}", file: null, decompressed: false, limits));
        Assert.Equal(Codes.Limit, error.Diagnostic.Code);
        Assert.Equal(13, error.Diagnostic.Span.Column);
    }

    [Fact]
    public void WritesCanonicalForm()
    {
        JsonObject value = new JsonObject()
            .Add("a", new JsonInteger(-5))
            .Add("e", new JsonObject())
            .Add("l", new JsonArray())
            .Add("s", new JsonString("q\"\\\b\t\n\f\r\u0001\u007f\u0081\u009f\u00a0\u00e9\u20ac"))
            .Add("n", new JsonArray().Add(new JsonBoolean(true)).Add(new JsonNull()));
        Assert.Equal(
            "{\n  \"a\": -5,\n  \"e\": {},\n  \"l\": [],\n  \"s\": \"q\\\"\\\\\\b\\t\\n\\f\\r\\u0001\\u007f\\u0081\\u009f\u00a0\u00e9\u20ac\",\n  \"n\": [true, null]\n}\n",
            JsonWriter.ToText(value));
    }

    [Theory]
    [InlineData("[1,2,3]", "[1, 2, 3]")]
    [InlineData("""["Head","LeftRing"]""", """["Head", "LeftRing"]""")]
    [InlineData("""["Head","a text"]""", "[\n    \"Head\",\n    \"a text\"\n  ]")]
    [InlineData("""["a",""]""", "[\n    \"a\",\n    \"\"\n  ]")]
    [InlineData("[[1,2],[]]", "[\n    [1, 2],\n    []\n  ]")]
    [InlineData("[{},{}]", "[\n    {},\n    {}\n  ]")]
    public void AListOfNumbersAndNamesTakesOneLine(string list, string expected)
    {
        string text = JsonWriter.ToText(new JsonObject().Add("a", JsonReader.Parse(list)));
        Assert.Equal("{\n  \"a\": " + expected + "\n}\n", text);
    }

    // The member of 32 numbers fits with its comma into column 100, and the one of 33 is filled.
    [Fact]
    public void ALongListIsFilledIntoLinesOfAHundredColumns()
    {
        for (int count = 1; count < 200; count++)
        {
            JsonArray list = new();
            list.Items.AddRange(Enumerable.Range(0, count).Select(static number => new JsonInteger(number * number)));
            JsonObject document = new JsonObject().Add("List", new JsonObject().Add("Items", list)).Add("End", new JsonArray());
            string text = JsonWriter.ToText(document);
            string[] lines = text.Split('\n');
            Assert.All(lines, static line => Assert.True(line.Length <= 100, userMessage: line));
            Assert.Equal(text, JsonWriter.ToText(JsonReader.Parse(text)));
            string joined = $"    \"Items\": [{string.Join(", ", values: list.Items.Select(static item => ((JsonInteger)item).Value))}]";
            Assert.Equal(joined.Length < 100, actual: lines.Contains(joined));
            if (joined.Length >= 100)
            {
                // Every line but the last has no place for the first word of the next one.
                string[] filled = [.. lines.Skip(3).TakeWhile(static line => line != "    ]")];
                Assert.All(filled.Zip(filled.Skip(1)), static pair => Assert.True(pair.First.Length + 1 + pair.Second.TrimStart().Split(' ')[0].Length > 98, userMessage: pair.First));
            }
        }
    }

    /// <summary>A row of a map and a kind of a legend take one line, in a new document and in a parsed one.</summary>
    [Fact]
    public void WritesTheRowsOfAMapOnSingleLines()
    {
        const string Text = """
            {
              "Ground": {
                "Legend": {
                  "H1": {"$class": "Hex", "ResourceId": 1},
                  "H2": {"$class": "Hex", "ResourceId": 2}
                },
                "Rows": [
                  "H1 H2",
                  ".  H1"
                ]
              },
              "Explored": {
                "Player[1]": [
                  "#.",
                  ".."
                ]
              },
              "Viewed": [
                "##",
                ".."
              ],
              "Cells": [
                [[], [{"$class": "Fire", "Turns": 3}]],
                [[], []]
              ],
              "$original": {
                "Fields": {
                  "MoveMarks": [
                    "3.",
                    ".."
                  ]
                }
              }
            }

            """;
        Assert.Equal(Text.ReplaceLineEndings("\n"), JsonWriter.ToText(JsonReader.Parse(Text)));
    }

    [Fact]
    public void WriterRefusesUnpairedSurrogates()
    {
        ConversionException error = Assert.Throws<ConversionException>(() => JsonWriter.ToText(new JsonString("\ud800")));
        Assert.Equal(Codes.Surrogate, error.Diagnostic.Code);
    }

    [Fact]
    public void WriterOutputHasNoByteOrderMarkAndOneFinalLineFeed()
    {
        byte[] bytes = JsonWriter.ToUtf8(new JsonObject().Add("a", new JsonString("\u00e9")));
        Assert.NotEqual(0xEF, bytes[0]);
        Assert.Equal((byte)'\n', bytes[^1]);
        Assert.NotEqual((byte)'\n', bytes[^2]);
        Assert.DoesNotContain((byte)'\r', collection: bytes);
    }

    [Fact]
    public void DiagnosticTextHasFileLineColumnCodeAndPath()
    {
        FormatDiagnostic d = new(Codes.Reference, Message: "Leader id 17 is absent from root.Leaders.")
        {
            File = "Save/edited.asg",
            Span = new TextSpan(0, Line: 42, Column: 19),
            Path = "root.Players[1].LeaderId",
        };
        Assert.Equal("Save/edited.asg:42:19 E_REFERENCE root.Players[1].LeaderId\nLeader id 17 is absent from root.Leaders.", d.ToString());
        FormatDiagnostic binary = new(Codes.Corrupt, Message: "Bad.") { File = "a.hsm", Offset = 0x41565, Profile = "world-hsm", Path = "root" };
        Assert.Equal("a.hsm:0x41565 E_CORRUPT root [world-hsm]\nBad.", binary.ToString());
    }
}
