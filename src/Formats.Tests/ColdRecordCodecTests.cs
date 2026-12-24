using System.Runtime.InteropServices;
using System.Text;
using Aow.Formats.Json;
using Aow.Formats.Original;
using Aow.Formats.Schema;
using Aow.Formats.Tree;
using Aow.Rtl;

namespace Aow.Formats.Tests;

/// <summary>
/// Several threads convert one record from a codec that has not been used yet. The rounds share a
/// barrier and a fresh codec, so a field table filled one entry at a time fails in a large share of rounds.
/// </summary>
public sealed class ColdRecordCodecTests : FormatsTest
{
    private const int Threads = 8;
    private const int PinnedRounds = 40;
    private const int DocumentRounds = 20;
    private const int LazyRounds = 20;

    [Fact]
    public void AColdRecordCodecConvertsDocumentsOnSeveralThreads()
    {
        int lazyFailures = CountLazy(out string? lazyError);
        int pinnedFailures = CountPinned(out string? pinnedError);
        int documentFailures = CountDocuments(out string? documentError);
        string first = pinnedError ?? documentError ?? lazyError ?? "";
        Assert.True(
            lazyFailures == 0 && pinnedFailures == 0 && documentFailures == 0,
            userMessage: $"Cold record codecs failed pinned {pinnedFailures}/{PinnedRounds}, documents {documentFailures}/{DocumentRounds}, lazy {lazyFailures}/{LazyRounds}. {first}");
    }

    /// <summary>Schemas built before the record is registered. The table is still cold at the barrier.</summary>
    private static int CountLazy(out string? error)
    {
        FormatSchema[] schemas = [.. Enumerable.Range(0, count: LazyRounds).Select(_ => Schema())];
        RecordCatalog.Register(new DictionaryRecordCatalog(typeof(ColdRaceRecord)));
        return Count(schemas, action: ConvertDocument, error: out error);
    }

    /// <summary>A fresh codec each round, built from the layout before the barrier.</summary>
    private static int CountPinned(out string? error)
    {
        RecordTypeInfo info = RecordTypeInfo.Describe(typeof(ColdRaceRecord));
        FormatSchema schema = Schema();
        error = null;
        int failures = 0;
        for (int round = 0; round < PinnedRounds; round++)
        {
            CatalogRecordCodec codec = new(info);
            if (!Run(() => ConvertPinned(codec, schema: schema), error: out string? roundError))
            {
                failures++;
                error ??= roundError;
            }
        }

        return failures;
    }

    /// <summary>A fresh schema each round. Every thread converts the same record document.</summary>
    private static int CountDocuments(out string? error)
    {
        FormatSchema[] schemas = [.. Enumerable.Range(0, count: DocumentRounds).Select(_ => Schema())];
        return Count(schemas, action: ConvertDocument, error: out error);
    }

    private static int Count(FormatSchema[] schemas, Action<FormatSchema> action, out string? error)
    {
        error = null;
        int failures = 0;
        foreach (FormatSchema schema in schemas)
        {
            FormatSchema round = schema;
            if (!Run(() => action(round), error: out string? roundError))
            {
                failures++;
                error ??= roundError;
            }
        }

        return failures;
    }

    private static void ConvertPinned(CatalogRecordCodec codec, FormatSchema schema)
    {
        TreeValue? read = codec.ReadTree(Fields(), site: Site(schema));
        RecordNode node = Assert.IsType<RecordNode>(read);
        Expect(node);
    }

    private static void ConvertDocument(FormatSchema schema)
    {
        JsonObject document = new JsonObject().Add("Value", value: Fields());
        ObjectNode root = DocumentBackend.Read(document, classValue: schema.Get("THolder"), schema, engine: "game");
        RecordNode node = Assert.IsType<RecordNode>(root.Find("Value"));
        Expect(node);
    }

    private static void Expect(RecordNode node)
    {
        for (int i = 0; i < ColdRaceRecord.FieldCount; i++)
        {
            IntegerNode number = Assert.IsType<IntegerNode>(node.Find($"A{i}"));
            Assert.Equal(expected: i + 1L, actual: number.Value);
        }
    }

    /// <summary>True when every thread converts the record. A thrown error or a timed-out thread is a failed round.</summary>
    private static bool Run(Action work, out string? error)
    {
        using Barrier barrier = new(Threads);
        Exception?[] errors = new Exception?[Threads];
        Thread[] threads = new Thread[Threads];
        for (int i = 0; i < Threads; i++)
        {
            int index = i;
            threads[i] = new Thread(() =>
            {
                try
                {
                    barrier.SignalAndWait();
                    work();
                }
                catch (Exception thrown)
                {
                    errors[index] = thrown;
                }
            })
            {
                IsBackground = true,
                Name = "cold-record",
            };
            threads[i].Start();
        }

        bool finished = true;
        foreach (Thread thread in threads)
        {
            if (!thread.Join(TimeSpan.FromSeconds(5)))
            {
                finished = false;
            }
        }

        Exception? thrownError = errors.FirstOrDefault(item => item is not null);
        error = thrownError?.ToString() ?? (finished ? null : "A thread was still in the codec after 5 seconds.");
        return finished && thrownError is null;
    }

    private static JsonObject Fields()
    {
        JsonObject record = new();
        for (int i = 0; i < ColdRaceRecord.FieldCount; i++)
        {
            _ = record.Add($"A{i}", value: new JsonInteger(i + 1));
        }

        return record;
    }

    private static DocumentSite Site(FormatSchema schema) => new()
    {
        Path = DocumentNodePath.Root,
        Schema = schema,
        Engine = "game",
        Context = new EncodeContext(schema, engine: "game", profile: "game", file: null, limits: FormatLimits.Default),
    };

    private static FormatSchema Schema() => FormatSchema.Load(Encoding.UTF8.GetBytes("""
        {"version": 3, "classes": [
          {"name": "TEObject", "id": 80, "properties": []},
          {"name": "THolder", "parent": "TEObject", "id": 7, "engines": ["game"], "properties": [
            {"name": "Value", "id": 1, "codec": "record", "record": "TColdRace", "size": 16}
          ]}
        ]}
        """), file: "cold-record.json");
}

/// <summary>Four integer fields, so a cold dictionary inserts four keys while other threads do the same.</summary>
[StoredLayout]
[StoredRecord("TColdRace")]
[StructLayout(LayoutKind.Explicit, Size = 16)]
internal struct ColdRaceRecord
{
    internal const int FieldCount = 4;

    [FieldOffset(0)] public int A0;
    [FieldOffset(4)] public int A1;
    [FieldOffset(8)] public int A2;
    [FieldOffset(12)] public int A3;
}
