using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Engine.Storage;
using Aow.Formats.Schema;
using Aow.Formats.Tree;
using Aow.Game;

using Aow.Rtl;
using static Aow.Rtl.IntegerObjects;

namespace Aow.Engine;

public enum IdWidth
{
    UnsignedByte,
    Byte,
    SByte,
    Int32,
    UInt16,
}

public static class PersistSupport
{
    /// <summary>The engine of a tree load, which <c>ReadWrite</c> reads as <c>Stream.Engine</c>.</summary>
    public static GameEngine Engine(this IPersister persister)
        => (persister.Factory as IEnginePersistableFactory)?.Engine
            ?? throw new InvalidOperationException("The load's factory names no engine.");

    /// <summary>The progress handler of a tree load, which <c>ReadWrite</c> reads as <c>Stream.ProgressHandler</c>. Null when the load has none.</summary>
    public static ProgressEvent? Progress(this IPersister persister) => (persister.Factory as IEnginePersistableFactory)?.Progress;

    /// <summary>Reports load progress the way <c>Stream.ShowProgress</c> does: to the load's handler, when it has one.</summary>
    public static void ShowProgress(this IPersister persister, EngineObject sender, string message, int percent)
        => persister.Progress()?.Invoke(sender, message: message, progression: percent);

    /// <summary>
    /// A catalog record. The value moves through its I/O image, which maps it without loss and
    /// which the record catalog describes under the image's bound record name.
    /// </summary>
    public static TValue Record<TImage, TValue>(this IPersister persister, string name, TValue value) where TImage : unmanaged, IRecordImage<TImage, TValue>
        => RecordValues.Transfer(persister, name, TImage.From(value)).ToValue();

    /// <summary>
    /// A required id. Loading the type's exact stored none value throws <see cref="InvalidOperationException"/>
    /// instead of producing a present sentinel id. A width with no distinct stored none has no refusal.
    /// </summary>
    public static T Id<T>(this IPersister persister, string name, T value, IdWidth width, int fallback = 0) where T : struct, IOriginalId<T>
    {
        int stored = Transfer(persister, name, value: StoredValue<T>(value.OriginalValue, width), width, fallback: StoredFallback<T>(fallback, width));
        int? storedNone = StoredNone<T>(width);
        return persister.Loading && value is IOptionalOriginalValue && stored == storedNone
            ? throw new InvalidOperationException($"{name} holds the none value {stored} for required {typeof(T).Name}.")
            : persister.Loading ? LoadId(persister, name, stored, width, candidate: T.FromInt32(stored)) : value;
    }

    public static T? OptionalId<T>(this IPersister persister, string name, T? value, IdWidth width, int? fallback = null) where T : struct, IOptionalOriginalId<T>
    {
        int storedNone = StoredNone<T>(width) ?? throw new InvalidOperationException($"{typeof(T).Name} none value {T.NoneValue} has no distinct stored form at {width}.");
        int stored = Transfer(persister, name, value: StoredValue<T>(value?.OriginalValue ?? T.NoneValue, width), width, fallback: StoredFallback<T>(fallback ?? T.NoneValue, width));
        return !persister.Loading ? value : stored == storedNone ? null : LoadId(persister, name, stored, width, candidate: T.FromInt32(stored));
    }

    /// <summary>
    /// A required id transferred with the raw integer persister, which writes zero instead of omitting it.
    /// Loading the type's exact stored none value throws <see cref="InvalidOperationException"/>.
    /// </summary>
    public static T RawId<T>(this IPersister persister, string name, T value, IdWidth width) where T : struct, IOriginalId<T>
    {
        int stored = TransferRaw(persister, name, value: StoredValue<T>(value.OriginalValue, width), width);
        int? storedNone = StoredNone<T>(width);
        return persister.Loading && value is IOptionalOriginalValue && stored == storedNone
            ? throw new InvalidOperationException($"{name} holds the none value {stored} for required {typeof(T).Name}.")
            : persister.Loading ? LoadId(persister, name, stored, width, candidate: T.FromInt32(stored)) : value;
    }

    /// <summary>
    /// An optional id transferred with the raw integer persister, which writes zero instead of omitting it.
    /// </summary>
    public static T? RawOptionalId<T>(this IPersister persister, string name, T? value, IdWidth width) where T : struct, IOptionalOriginalId<T>
    {
        int storedNone = StoredNone<T>(width) ?? throw new InvalidOperationException($"{typeof(T).Name} none value {T.NoneValue} has no distinct stored form at {width}.");
        int stored = TransferRaw(persister, name, value: StoredValue<T>(value?.OriginalValue ?? T.NoneValue, width), width);
        return !persister.Loading ? value : stored == storedNone ? null : LoadId(persister, name, stored, width, candidate: T.FromInt32(stored));
    }

    private static T LoadId<T>(IPersister persister, string name, int stored, IdWidth width, T candidate) where T : struct, IOriginalId<T>
    {
        string targetType = stored == byte.MaxValue && width == IdWidth.UnsignedByte
            ? $"{typeof(T).Name}. Version 11 stores none as 255"
            : typeof(T).Name;
        PersistNarrowing.RequireFit(persister, name, stored, fits: candidate.OriginalValue == stored, targetType: targetType);
        return candidate;
    }

    private static int Transfer(IPersister persister, string name, int value, IdWidth width, int fallback) => width switch
    {
        IdWidth.UnsignedByte => persister.UnsignedByte(name, value, fallback: fallback),
        IdWidth.Byte => persister.Byte(name, value, fallback: fallback),
        IdWidth.SByte => persister.SByte(name, value, fallback, allowNaturalWidth: true),
        IdWidth.Int32 => persister.Int32(name, value, fallback),
        IdWidth.UInt16 => persister.UInt16(name, value, fallback: fallback),
        _ => throw new ArgumentOutOfRangeException(nameof(width)),
    };

    private static int TransferRaw(IPersister persister, string name, int value, IdWidth width) => width switch
    {
        IdWidth.Byte => persister.RawByte(name, value),
        IdWidth.SByte => persister.RawSByte(name, value, allowNaturalWidth: true),
        IdWidth.Int32 => persister.RawInt32(name, value: value),
        IdWidth.UnsignedByte or IdWidth.UInt16 or _ => throw new ArgumentOutOfRangeException(nameof(width)),
    };

    private static int StoredFallback<T>(int fallback, IdWidth width) where T : struct, IOriginalId<T>
    {
        if (StoredNone<T>(width) is not int storedNone)
        {
            return fallback;
        }

        int originalPattern = width switch
        {
            IdWidth.UnsignedByte or IdWidth.Byte => unchecked((byte)T.NoneValue),
            IdWidth.SByte => unchecked((sbyte)T.NoneValue),
            IdWidth.UInt16 => unchecked((ushort)T.NoneValue),
            IdWidth.Int32 => T.NoneValue,
            _ => throw new ArgumentOutOfRangeException(nameof(width)),
        };
        return fallback == T.NoneValue || fallback == originalPattern ? storedNone : fallback;
    }

    private static int StoredValue<T>(int value, IdWidth width) where T : struct, IOriginalId<T>
        => value == T.NoneValue && StoredNone<T>(width) is int storedNone ? storedNone : value;

    private static int? StoredNone<T>(IdWidth width) where T : struct, IOriginalId<T>
    {
        return width switch
        {
            IdWidth.UnsignedByte or IdWidth.Byte or IdWidth.SByte when T.FromOriginal(unchecked((byte)T.NoneValue)) is not null => null,
            IdWidth.UnsignedByte or IdWidth.SByte => unchecked((sbyte)T.NoneValue),
            IdWidth.Byte => unchecked((byte)T.NoneValue),
            IdWidth.Int32 => T.NoneValue,
            // An id type that names its own stored none keeps it, even where a present id has the
            // same stored value (AbilityId, IOriginalId.StoredUInt16None).
            IdWidth.UInt16 when T.StoredUInt16None is int storedNone => storedNone,
            IdWidth.UInt16 when T.FromOriginal(unchecked((ushort)T.NoneValue)) is not null => null,
            IdWidth.UInt16 when T.NoneValue is >= -1 and <= 65_535 => unchecked((ushort)T.NoneValue),
            _ => null,
        };
    }

    public static void Int32Array(this IPersister persister, string name, Span<int> values)
    {
        List<int> list = [.. values];

        persister.List(name, items: list, static (slot, item) => slot.Int32(item));
        if (!persister.Loading)
        {
            return;
        }

        if (list.Count > values.Length)
        {
            throw new InvalidOperationException($"{name} holds at most {values.Length} values.");
        }

        for (int i = 0; i < values.Length; i++)
        {
            values[i] = i < list.Count ? list[i] : 0;
        }
    }

    public static void UInt16Array(this IPersister persister, string name, Span<ushort> values)
    {
        List<int> list = [.. values.ToArray()];

        persister.List(name, items: list, static (slot, item) => slot.UInt16(item));
        if (!persister.Loading)
        {
            return;
        }

        if (list.Count > values.Length)
        {
            throw new InvalidOperationException($"{name} holds at most {values.Length} values.");
        }

        for (int i = 0; i < values.Length; i++)
        {
            values[i] = i < list.Count ? persister.Narrow<ushort>($"{name}[{i}]", list[i]) : (ushort)0;
        }
    }

    /// <summary>
    /// A TIntegerList stream (Delphi <c>rwStreamProc</c> with <c>LoadFromStream</c> and
    /// <c>SaveToStream</c>). <paramref name="defaultValue"/> is the list's default. The default and
    /// the items are stored, an empty list included. A present member replaces the items, as
    /// <c>LoadFromStream</c> does, and returns the stored default. An absent member leaves the list
    /// as it was, and a save or an absent member returns <paramref name="defaultValue"/>.
    /// </summary>
    public static int Int32List(this IPersister persister, string name, List<int> list, int defaultValue)
    {
        bool present = persister.Has(name);
        List<int> items = [.. list];
        int stored = persister.Int32List(name, items, defaultValue: defaultValue);
        if (!persister.Loading || !present)
        {
            return defaultValue;
        }

        LoadPayload(() =>
        {
            list.Clear();
            list.AddRange(items);
        });
        return stored;
    }

    /// <summary>
    /// A TByteList stream, with the presence and the returned default of
    /// <see cref="Int32List(IPersister, string, List{int}, int)"/>. A present member replaces the
    /// items and returns the stored default. A save or an absent member returns
    /// <paramref name="defaultValue"/>.
    /// </summary>
    public static byte ByteList(this IPersister persister, string name, List<byte> list, byte defaultValue)
    {
        bool present = persister.Has(name);
        List<byte> items = [.. list];
        byte stored = persister.ByteList(name, items, defaultValue: defaultValue);
        if (!persister.Loading || !present)
        {
            return defaultValue;
        }

        LoadPayload(() =>
        {
            list.Clear();
            list.AddRange(items);
        });
        return stored;
    }

    /// <summary>
    /// A TBitList stream. The save writes what <c>SaveToStream</c> writes. A present member loads
    /// its stored bits. With the emulation switch off, the count stays the stored count. With the
    /// switch on, the count is raised to the capacity as <c>LoadFromStream</c> raises it, and the
    /// load takes the bytes past the stored bits (<see cref="BitListImage.ReadPast"/>,
    /// <see cref="BitListOverRead"/>, deviations.md). An absent member leaves the list as it was.
    /// A load returns the stored image, for <see cref="BitListOverRead"/>, and null when the member
    /// is absent.
    /// </summary>
    public static BitListImage? BitList(this IPersister persister, string name, BitList list)
    {
        if (persister.BitList(name, value: list.SaveImage()) is not { } stored || !persister.Loading)
        {
            return null;
        }

        bool emulateOriginalBugs = persister.EmulatesOriginalBugs();
        BitListImage loaded = emulateOriginalBugs ? stored : stored with { ReadPast = null };
        LoadPayload(() => list.LoadImage(loaded, raiseCountToCapacity: emulateOriginalBugs));
        return stored;
    }

    /// <summary>
    /// True when the load emulates the original's bugs that the port fixes, for a comparison with
    /// the original (<see cref="IEnginePersistableFactory.EmulateOriginalBugs"/>, deviations.md).
    /// </summary>
    public static bool EmulatesOriginalBugs(this IPersister persister) => (persister.Factory as IEnginePersistableFactory)?.EmulateOriginalBugs ?? false;

    public static bool OwnDocument(this IPersister persister) => (persister.Factory as IEnginePersistableFactory)?.OwnDocument ?? false;

    /// <summary>
    /// A port-only set. A save with the emulation switch off stores <paramref name="live"/>, including
    /// the empty set. A save with the switch on stores nothing. A load with the switch off returns the
    /// stored set through <paramref name="loaded"/> and leaves the live field alone. A load with the
    /// switch on skips a present member. An absent member returns false. <paramref name="storeWhen"/>
    /// is the value-level presence rule, and a false value omits the member.
    /// </summary>
    public static bool PortSet<F>(this IPersister persister, string name, F live, out F loaded, bool storeWhen = true) where F : unmanaged, Enum
    {
        loaded = default;
        if (persister.Loading)
        {
            if (!persister.Has(name))
            {
                return false;
            }

            if (persister.EmulatesOriginalBugs())
            {
                persister.Skip(name);
                return false;
            }

            loaded = persister.Set(name, value: default(F));
            return true;
        }

        if (storeWhen && !persister.EmulatesOriginalBugs())
        {
            _ = persister.Set(name, value: live);
        }

        return false;
    }

    /// <summary>
    /// A port-only integer. A save with the emulation switch off stores <paramref name="live"/>.
    /// A load with the switch off returns the stored value and leaves the live field alone. A load
    /// with the switch on skips a present member. An absent member returns false. <paramref name="storeWhen"/>
    /// is the value-level presence rule, and a false value omits the member.
    /// </summary>
    public static bool PortInt32(this IPersister persister, string name, int live, out int loaded, bool storeWhen = true)
    {
        loaded = 0;
        if (persister.Loading)
        {
            if (!persister.Has(name))
            {
                return false;
            }

            if (persister.EmulatesOriginalBugs())
            {
                persister.Skip(name);
                return false;
            }

            loaded = persister.Int32(name, value: 0);
            return true;
        }

        if (storeWhen && !persister.EmulatesOriginalBugs())
        {
            _ = persister.Int32(name, value: live);
        }

        return false;
    }

    /// <summary>
    /// A port-only id list. A save with the emulation switch off stores <paramref name="liveIds"/> when
    /// it holds an id. An empty list is absent unless <paramref name="storeEmpty"/> is true, and then
    /// the empty list is stored. A save with the switch on stores nothing. A load with the switch off
    /// returns the stored ids, and an explicit empty list returns an empty array. A load with the
    /// switch on skips a present member. An absent member returns null.
    /// </summary>
    public static int[]? PortIdList(this IPersister persister, string name, IReadOnlyList<int> liveIds, bool storeEmpty = false)
    {
        if (persister.Loading)
        {
            if (!persister.Has(name))
            {
                return null;
            }

            if (persister.EmulatesOriginalBugs())
            {
                persister.Skip(name);
                return null;
            }

            List<int> ids = [];
            _ = persister.Int32List(name, items: ids, defaultValue: 0);
            return [.. ids];
        }

        if (!persister.EmulatesOriginalBugs() && (storeEmpty || liveIds.Count > 0))
        {
            int[] ids = new int[liveIds.Count];
            for (int index = 0; index < ids.Length; index++)
            {
                ids[index] = liveIds[index];
            }

            _ = persister.Int32List(name, items: ids, defaultValue: 0);
        }

        return null;
    }

    /// <summary>
    /// The bytes <c>TBitList.LoadFromStream</c> reads past a stored bit list. <c>SetCapacity</c> puts
    /// the default into each new bit through <c>Put</c>, and <c>Put</c> past the count raises the
    /// count, so the count is the capacity, a multiple of 32, when <c>Stream.Read(FList^, (FCount +
    /// 7) shr 3)</c> reads the bits (Engine.pas 4743 to 4789). The read takes up to 3 bytes past the
    /// stored bits: the data the owner stores after the list. The original backend writes that
    /// data from the members <paramref name="following"/> persists, in the owner's stored class,
    /// and those bytes become the bits past the stored ones, as the stream load leaves them. A
    /// following datum shorter than the read leaves the rest of the bits at the default. A load
    /// from an image already took those bytes from the image, the data after the owner included
    /// (<see cref="BitListImage.ReadPast"/>), so this rebuild serves a load from a document only.
    /// It emulates a bug of the original, so it runs only on a load that emulates them
    /// (<see cref="EmulatesOriginalBugs"/>, deviations.md).
    /// </summary>
    public static void BitListOverRead(this IPersister persister, BitList list, BitListImage stored, EngineObject owner, Action<IPersister> following)
    {
        int extra = ((list.Count + 7) >> 3) - stored.Bits.Length;
        if (!persister.EmulatesOriginalBugs() || extra <= 0 || stored.ReadPast is not null)
        {
            return;
        }

        ObjectNode node = TreeWriter.Write(new MemberGroup(following), factory: persister.Factory);
        FormatSchema schema = FormatSchema.Current;
        byte[] data = OriginalBackend.WriteData(node, classValue: schema.Get(NameTable.Stored(owner.GetType())), schema: schema, engine: "game");
        Span<byte> bits = list.List.Span;
        for (int i = 0; i < extra && i < data.Length; i++)
        {
            bits[stored.Bits.Length + i] = data[i];
        }
    }

    // Some members of an owner, persisted as an object of their own.
    private sealed class MemberGroup(Action<IPersister> body) : IPersistable
    {
        public void Persist(IPersister persister) => body(persister);
    }

    /// <summary>
    /// The load of a stream callback's payload. The original stream procedure runs the load
    /// procedure inside an exception block with an empty handler (Engine.pas 10157), so a payload
    /// that fails to load keeps what its load did and the object's load goes on.
    /// </summary>
    public static void LoadPayload(Action load)
    {
        try
        {
            load();
        }
        catch (Exception error)
        {
            // rwStreamProc ignores the failure.
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
        }
    }

    /// <summary>
    /// True when the translate stream visits the object (<see cref="TranslatePersister"/>). The
    /// original <c>ReadWrite</c> ran under that stream's mode (read, text only, translate), and a
    /// tree method asks this where that mode visited other members than a save does.
    /// </summary>
    public static bool Translating(this IPersister persister) => persister is TranslatePersister;

    /// <summary>
    /// Sets the error handler of the translate stream that visits the object, as the original
    /// <c>ReadWrite</c> of a map in the editor sets it on its stream. Other persisters take the
    /// handler their caller passes to the load.
    /// </summary>
    public static void SetTranslateErrorHandler(this IPersister persister, TranslateVisit.TranslateErrorHandler handler)
    {
        if (persister is TranslatePersister translate)
        {
            translate.Stream.SetErrorHandler(handler);
        }
    }

    public static void Lines(this IPersister persister, string name, DelphiStringCollection lines)
    {
        if (persister is TranslatePersister translate)
        {
            translate.Lines(lines);
            return;
        }

        List<string> copy = [with(lines.Count)];
        copy.AddRange(lines);
        persister.Lines(name, lines: copy);
        if (!persister.Loading)
        {
            return;
        }

        lines.BeginUpdate();
        try
        {
            lines.Clear();
            foreach (string line in copy)
            {
                _ = lines.Add(line);
            }
        }
        finally
        {
            lines.EndUpdate();
        }
    }

    public static void LinesWithValues(this IPersister persister, string name, DelphiStringCollection lines)
    {
        if (persister is TranslatePersister translate)
        {
            translate.Lines(lines);
            return;
        }

        List<string> copy = [with(lines.Count)];
        List<int> objects = [with(lines.Count)];
        for (int i = 0; i < lines.Count; i++)
        {
            copy.Add(lines[i]);
            objects.Add(ObjectToInt(lines.Objects[i]));
        }
        persister.LinesWithObjects(name, lines: copy, objects);
        if (!persister.Loading)
        {
            return;
        }

        lines.BeginUpdate();
        try
        {
            lines.Clear();
            for (int i = 0; i < copy.Count; i++)
            {
                _ = lines.AddObject(copy[i], item: IntToObject(objects[i]));
            }
        }
        finally
        {
            lines.EndUpdate();
        }
    }
}
