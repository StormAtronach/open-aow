using System.Buffers.Binary;
using System.Text;
using Aow.Engine;
using Aow.Engine.Collections;
using Aow.Formats;
using Aow.Formats.Json;
using Aow.Formats.Original;
using Aow.Formats.Schema;
using Aow.Formats.Tree;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Units;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

/// <summary>
/// The resource payload adapters of <see cref="PersistSupport"/> load what the stream methods load.
/// An image sequence list loaded through the tree draws once per frame-table layer, in the order
/// and at the point of <c>TImageSequence.LoadFromStream</c>. Each path starts from the same picture
/// seed, so both paths end on the same image indices. In port mode that draw leaves
/// <c>RandSeed</c> unchanged. Under the emulation switch it advances <c>RandSeed</c>. The terrain
/// list, the ILB library and the unit index list collection load the same state as their stream
/// loads, through both backends.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class ResourcePayloadTests
{
    private const int Seed = 20261112;

    private static readonly FormatSchema s_schema = FormatSchema.Current;

    private static EnginePersistableFactory Factory => field ??= new(EngineFixture.Engine);

    [Fact]
    public void ASequenceListLoadedThroughTheTreeDrawsWhereTheStreamLoadDraws()
    {
        byte[] payload = Sequences();
        using ImageSequenceList viaStream = new(null, imageLibrary: null);
        BeginLoadPath();
        StreamLoad(viaStream, payload: payload);
        int streamSeed = EngineFixture.Engine.Random.Seed;
        int streamPicture = PresentationRandom.GetSeed(emulate: false);
        AssertDrew(draws: 3, gameSeed: streamSeed, pictureSeed: streamPicture);
        foreach (ObjectNode tree in Backends(tree: Stored("MapObjectResource", property: "ImageSequenceList", payload), className: "MapObjectResource"))
        {
            Holder viaTree = new((persister, self) => GamePersistence.ImageSequences(persister, name: "ImageSequenceList", list: self.Sequences));
            BeginLoadPath();
            TreeReader.Read(tree, objectValue: viaTree, factory: Factory);
            Assert.Equal(streamSeed, EngineFixture.Engine.Random.Seed);
            Assert.Equal(streamPicture, PresentationRandom.GetSeed(emulate: false));
            Assert.Equal(Indices(viaStream), Indices(viaTree.Sequences));
            Assert.Equal(StreamSaved(viaStream), StreamSaved(viaTree.Sequences));
            viaTree.Dispose();
        }

        // The save writes what SaveToStream writes and draws nothing.
        BeginLoadPath();
        ObjectNode written = TreeWriter.Write(new Holder((persister, _) => GamePersistence.ImageSequences(persister, name: "ImageSequenceList", list: viaStream)), factory: Factory);
        Assert.Equal(Seed, EngineFixture.Engine.Random.Seed);
        Assert.Equal(Seed, PresentationRandom.GetSeed(emulate: false));
        Assert.Equal(StreamSaved(viaStream), Payload("MapObjectResource", property: "ImageSequenceList", tree: written));
    }

    [Fact]
    public void AnAbsentSequenceListLeavesTheListAndDrawsNothing()
    {
        Holder holder = new((persister, self) => GamePersistence.ImageSequences(persister, name: "ImageSequenceList", list: self.Sequences));
        StreamLoad(holder.Sequences, payload: Sequences());
        BeginLoadPath();
        TreeReader.Read(new ObjectNode(null, slot: null), objectValue: holder, factory: Factory);
        Assert.Equal(Seed, EngineFixture.Engine.Random.Seed);
        Assert.Equal(Seed, PresentationRandom.GetSeed(emulate: false));
        Assert.Equal(3, holder.Sequences.Count);
        holder.Dispose();
    }

    // TTerrainList.SaveToStream (HSEngine.pas:1569) packs the trailing pairs of none and writes the
    // count and the pairs, LoadFromStream (HSEngine.pas:1562) reads them back. The stream methods
    // are gone with the last ReadWrite that called them (issue 185 PE-3-i), so the image is spelled
    // out: two pairs, terrain 1 with no overlay (-2), then no terrain with overlay 4.
    [Fact]
    public void ATerrainListStoresAndLoadsThePackedPairs()
    {
        TerrainList source = new();
        source.SetTerrain(0, value: 1);
        source.SetOverlay(1, overlayNumber: 4);
        source.SetTerrain(3, value: -2);
        ObjectNode written = TreeWriter.Write(new Holder((persister, _) => GamePersistence.TerrainList(persister, name: "TerrainList", list: source)), factory: Factory);
        byte[] payload = [2, 0, 0, 0, 1, 0xFE, 0xFE, 4];
        Assert.Equal(2, source.Count);
        Assert.Equal(payload, Payload("MapObjectResource", property: "TerrainList", tree: written));
        foreach (ObjectNode tree in Backends("MapObjectResource", tree: Stored("MapObjectResource", property: "TerrainList", payload)))
        {
            TerrainList loaded = new();
            loaded.SetTerrain(5, value: 9);
            TreeReader.Read(tree, objectValue: new Holder((persister, _) => GamePersistence.TerrainList(persister, name: "TerrainList", list: loaded)), factory: Factory);
            Assert.Equal(2, loaded.Count);
            Assert.Equal([1, -2], new[] { loaded.GetTerrain(0).ToOriginal(), loaded.GetTerrain(1).ToOriginal() });
            Assert.Equal([-2, 4], new[] { loaded.GetOverlay(0).ToOriginal(), loaded.GetOverlay(1).ToOriginal() });
        }
    }

    [Fact]
    public void AnImageLibraryLoadsThroughItsStreamLoad()
    {
        byte[] payload = Library();
        using ImageLibrary viaStream = new(null);
        viaStream.LoadFromStream(new MemoryStream(payload));
        foreach (ObjectNode tree in Backends("MapObjectResource", tree: Stored("MapObjectResource", property: "ImageLibrary", payload)))
        {
            using ImageLibrary loaded = new(null);
            TreeReader.Read(tree, objectValue: new Holder((persister, _) => GamePersistence.ImageLibrary(persister, name: "ImageLibrary", library: loaded)), factory: Factory);
            Assert.Equal(viaStream.Count, loaded.Count);
        }
    }

    [Fact]
    public void AUnitIndexListCollectionIsItsFlatList()
    {
        int[] items = [198, 201, 199, -1, -1, -1, -1, -1, 203, 200];
        using UnitIndexListCollection source = new();
        source.Units.Items.AddRange(items);
        ObjectNode written = TreeWriter.Write(new Holder((persister, _) => GamePersistence.UnitIndexListCollection(persister, name: "Defenders", collection: source)), factory: Factory);
        byte[] payload = Flat(-1, items);
        Assert.Equal(payload, Payload("StructureResource", property: "Defenders", tree: written));
        JsonObject document = DocumentBackend.Write(written, classValue: s_schema.Get("StructureResource"), s_schema, engine: "game");
        Assert.Equal("[[198, 201, 199], [203, 200]]", Compact(document["Defenders"]!));
        Assert.Equal("""{"count": 10}""", Compact(((JsonObject)document["$original"]!)["Defenders"]!));
        foreach (ObjectNode tree in Backends("StructureResource", tree: Stored("StructureResource", property: "Defenders", payload)))
        {
            using UnitIndexListCollection loaded = new();
            TreeReader.Read(tree, objectValue: new Holder((persister, _) => GamePersistence.UnitIndexListCollection(persister, name: "Defenders", collection: loaded)), factory: Factory);
            Assert.Equal(items, loaded.Units.Items);
            Assert.Equal(-1, loaded.Units.Default);
            Assert.Equal(3, loaded.GetCollectionCount(0));
            Assert.Equal(2, loaded.GetCollectionCount(1));
        }
    }

    // A load sets the capacity in whole 32-bit words and extends the count to it, as Delphi's
    // TBitList.SetCapacity does through Put, so a stored list loads whole only at a count of a
    // multiple of 32. TBitList.SaveToStream (Engine.pas:4791) writes the default byte, the count and
    // the bytes of the bits: a list of count 13 saves 2 bytes of bits. The stream methods went with
    // the last ReadWrite that called them (issue 185 PE-3-i), so the images are spelled out. The
    // direct LoadImage call omits the flag, so the count still rises to the capacity. Count 32
    // with the default byte 2 loads the stored image through both backends.
    [Fact]
    public void ABitListLoadsTheImageTheStreamLoads()
    {
        BitList counted = new() { Count = 13 };
        counted[0] = true;
        counted[2] = true;
        counted[12] = true;
        ObjectNode saved = TreeWriter.Write(new Holder((persister, _) => PersistSupport.BitList(persister, name: "AIValidAttackPlayers", list: counted)), factory: Factory);
        Assert.Equal([0, 13, 0, 0, 0, 0x05, 0x10], Payload("Player", property: "AIValidAttackPlayers", tree: saved));

        byte[] payload = [2, 32, 0, 0, 0, 0x05, 0x10, 0x00, 0x80];
        BitList source = [];
        source.LoadImage(new BitListImage(Default: 2, Count: 32, Bits: [0x05, 0x10, 0x00, 0x80]));
        ObjectNode written = TreeWriter.Write(new Holder((persister, _) => PersistSupport.BitList(persister, name: "AIValidAttackPlayers", list: source)), factory: Factory);
        Assert.Equal(payload, Payload("Player", property: "AIValidAttackPlayers", tree: written));
        foreach (ObjectNode tree in Backends("Player", tree: Stored("Player", property: "AIValidAttackPlayers", payload)))
        {
            BitList loaded = [];
            _ = loaded.Add(true);
            TreeReader.Read(tree, objectValue: new Holder((persister, _) => PersistSupport.BitList(persister, name: "AIValidAttackPlayers", list: loaded)), factory: Factory);
            Assert.Equal(payload, BitImage(loaded));
            Assert.True(loaded[31]);
            Assert.False(loaded[30]);
        }
        BitList untouched = [];
        _ = untouched.Add(true);
        byte[] before = BitImage(untouched);
        TreeReader.Read(new ObjectNode(null, slot: null), objectValue: new Holder((persister, _) => PersistSupport.BitList(persister, name: "AIValidAttackPlayers", list: untouched)), factory: Factory);
        Assert.Equal(before, BitImage(untouched));
    }

    // The bytes TBitList.SaveToStream writes for a list: its default byte, its count and its bits.
    private static byte[] BitImage(BitList list)
    {
        BitListImage image = list.SaveImage();
        byte[] bytes = new byte[5 + image.Bits.Length];
        bytes[0] = image.Default;
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(start: 1), value: image.Count);
        image.Bits.CopyTo(bytes, index: 5);
        return bytes;
    }

    // TImageSequenceList.LoadFromStream (ImageLib.pas:8959): the count, then per entry a nil flag
    // and the chain, which TImageSequence.LoadFromStream reads. The list's own stream methods went
    // with the last ReadWrite that called them (issue 185 PE-3-i), so the test holds them as the
    // reference over the chain methods the port keeps.
    private static void StreamLoad(ImageSequenceList list, byte[] payload)
    {
        using MemoryStream stream = new(payload);
        using BinaryReader reader = new(stream);
        list.DestroyItems();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            if (reader.ReadBoolean())
            {
                _ = list.Add(null);
                continue;
            }
            ImageSequence sequence = new(list);
            sequence.LoadFromStream(stream);
            _ = list.Add(sequence);
        }
    }

    // TImageSequenceList.SaveToStream (ImageLib.pas:8986): the count after ReduceCount, then per
    // entry a nil flag and the chain.
    private static byte[] StreamSaved(ImageSequenceList list)
    {
        using MemoryStream stream = new();
        _ = list.ReduceCount();
        stream.Write(BitConverter.GetBytes(list.Count));
        for (int i = 0; i < list.Count; i++)
        {
            ImageSequence? sequence = list.GetImageSequence(i);
            stream.WriteByte(sequence is null ? (byte)1 : (byte)0);
            sequence?.SaveToStream(stream);
        }
        return stream.ToArray();
    }

    // One load path starts from the same game seed and the same picture seed.
    private static void BeginLoadPath()
    {
        EngineFixture.Engine.Random.Seed = Seed;
        PresentationRandom.SetSeed(Seed, emulate: false);
    }

    // Port mode advances the picture seed and leaves the game seed. Emulation does the opposite.
    private static void AssertDrew(int draws, int gameSeed, int pictureSeed)
    {
        int advanced = Advance(Seed, draws);
        if (GateSwitches.EmulateOriginalBugs)
        {
            Assert.Equal(advanced, gameSeed);
            Assert.Equal(Seed, pictureSeed);
        }
        else
        {
            Assert.Equal(Seed, gameSeed);
            Assert.Equal(advanced, pictureSeed);
        }
    }

    // The seed after the given number of picture draws.
    private static int Advance(int seed, int draws)
    {
        for (int i = 0; i < draws; i++)
        {
            seed = unchecked((seed * 0x08088405) + 1);
        }

        return seed;
    }

    // The stored image index of every layer, in entry and layer order.
    private static List<int> Indices(ImageSequenceList list)
    {
        List<int> indices = [];
        for (int i = 0; i < list.Count; i++)
        {
            for (ImageSequence? sequence = list.GetImageSequence(i); sequence is not null; sequence = sequence.Next)
            {
                indices.Add(sequence.ImageIndex);
            }
        }

        return indices;
    }

    // The tree of one stored payload, read by the direct path from its bytes.
    private static ObjectNode Stored(string className, string property, byte[] payload)
    {
        SchemaProperty prop = s_schema.Get(className).PropertyByName(property)!;
        DecodeContext context = new(payload, s_schema, engine: "game", profile: "game", file: null, limits: FormatLimits.Default);
        ObjectNode node = new(null, slot: null);
        node.Add(property, prop.Codec.ReadImage(context, start: 0, end: payload.Length, frame: new ImageFrame { Property = prop, Id = prop.Id!.Value, Path = DocumentNodePath.Root.Member(property) }));
        return node;
    }

    // The bytes the direct path writes for one member of a tree.
    private static byte[] Payload(string className, string property, ObjectNode tree)
    {
        SchemaProperty prop = s_schema.Get(className).PropertyByName(property)!;
        EncodeContext context = new(s_schema, engine: "game", profile: "game", file: null, limits: FormatLimits.Default);
        ByteBuffer data = new();
        prop.Codec.WriteImage(tree.Find(property)!, context, data, frame: new ImageFrame { Property = prop, Id = prop.Id!.Value, Path = DocumentNodePath.Root.Member(property) });
        return data.ToArray();
    }

    // The same tree read back from its object image and from its document.
    private static IEnumerable<ObjectNode> Backends(string className, ObjectNode tree)
    {
        SchemaClass classValue = s_schema.Get(className);
        yield return OriginalBackend.Read(OriginalBackend.Write(tree, classValue, s_schema, engine: "game"), classValue, s_schema, engine: "game");
        yield return DocumentBackend.Read(DocumentBackend.Write(tree, classValue, s_schema, engine: "game"), classValue, s_schema, engine: "game");
    }

    // Three entries: a chain of a FrameTable, a RandomFrameTable and a plain layer, a nil entry, and
    // a chain of a Random layer and a FrameTable layer. The frame-table layers store image indices
    // the load replaces.
    private static byte[] Sequences()
    {
        using MemoryStream memory = new();
        using BinaryWriter writer = new(memory);
        writer.Write(3);
        writer.Write((byte)0);
        Layer(writer, library: "Units", mode: SequenceMode.FrameTable, imageIndex: 99, frames: [3, 5, 7], next: true);
        Layer(writer, library: "Units", mode: SequenceMode.RandomFrameTable, imageIndex: 0, frames: [1, 2], next: true);
        Layer(writer, library: "", mode: SequenceMode.None, imageIndex: 6, frames: null, next: false);
        writer.Write((byte)1);
        writer.Write((byte)0);
        Layer(writer, library: "fx", mode: SequenceMode.Random, imageIndex: 4, frames: null, next: true);
        Layer(writer, library: "fx", mode: SequenceMode.FrameTable, imageIndex: 70, frames: [8], next: false);
        writer.Flush();
        return memory.ToArray();
    }

    private static void Layer(BinaryWriter writer, string library, SequenceMode mode, int imageIndex, int[]? frames, bool next)
    {
        writer.Write(library.Length);
        writer.Write(Cp1252.Encode(library));
        writer.Write((byte)1);
        writer.Write((byte)2);
        writer.Write((byte)mode);
        writer.Write(imageIndex);
        writer.Write(-3);
        writer.Write(5);
        if (frames is not null)
        {
            writer.Write(0);
            writer.Write(frames.Length);
            foreach (int frame in frames)
            {
                writer.Write(frame);
            }
        }
        writer.Write(next ? (byte)1 : (byte)0);
    }

    // The smallest library the writer makes: the header, no palette and the index terminator.
    private static byte[] Library()
    {
        byte[] bytes = new byte[32];
        "\u0004ILB\0"u8.CopyTo(bytes);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(8), value: 4f);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(12), value: 24);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(16), value: 32);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(20), value: 32);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(28), value: -1);
        return bytes;
    }

    // A TIntegerList image with its canonical runs.
    private static byte[] Flat(int defaultValue, int[] items)
    {
        using MemoryStream memory = new();
        using BinaryWriter writer = new(memory);
        writer.Write(defaultValue);
        writer.Write(items.Length);
        int i = 0;
        while (i < items.Length)
        {
            if (items[i] != defaultValue)
            {
                writer.Write(items[i++]);
                continue;
            }
            int run = 0;
            while (i < items.Length && items[i] == defaultValue)
            {
                run++;
                i++;
            }
            writer.Write(defaultValue);
            writer.Write(run);
        }
        writer.Flush();
        return memory.ToArray();
    }

    private static string Compact(JsonValue value)
    {
        StringBuilder text = new();
        JsonWriter.WriteCompact(text, value);
        return text.ToString();
    }

    // One object whose persist body is the adapter under test.
    private sealed class Holder(Action<IPersister, Holder> body) : IPersistable, IDisposable
    {
        public ImageSequenceList Sequences { get; } = new(null, imageLibrary: null);

        public void Persist(IPersister persister) => body(persister, this);

        public void Dispose() => Sequences.Dispose();
    }
}
