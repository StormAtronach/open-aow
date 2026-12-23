// The one draw entry for an image asked by index. A present image returns with no allocation
// and no string work. A miss names the caller, the library and the index, and the warning is
// logged once for that image. The product keeps the log and one sink. Tests install the sink
// and own the list.
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using Aow.Rtl;

namespace Aow.Game.Draw.Images;

internal static class ImageDraw
{
    private static readonly Lock s_gate = new();

    private static readonly HashSet<MissKey> s_seen = [];

    [ThreadStatic]
    private static bool s_hasLast;

    [ThreadStatic]
    private static string s_lastName = "";

    [ThreadStatic]
    private static int s_lastIndex;

    [ThreadStatic]
    private static bool s_lastNamesCaller;

    [ThreadStatic]
    private static string s_lastCaller = "";

    internal static Action<ImageMiss>? Sink { get; set; }

    // A draw that throws today when the library or the slot is absent.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static LibraryImage Required(CustomImageLibrary? library, int index)
    {
        if (library is not null && (uint)index < (uint)library.Count)
        {
            LibraryImage? image = library.Get(index);
            if (image is not null)
            {
                return image;
            }
        }

        return MissingRequired(library, index, child: false);
    }

    // ImageExist, then a draw. A hole returns null and is recorded. An index below 0 on a live
    // library is a frame with nothing to draw, and it is not a miss. A null library throws, as
    // ImageExist did, including when the index is below 0.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static LibraryImage? Optional(CustomImageLibrary? library, int index)
    {
        if (library is not null && (uint)index < (uint)library.Count)
        {
            LibraryImage? image = library.Get(index);
            if (image is not null)
            {
                return image;
            }
        }

        return index < 0 && library is not null ? null : MissingOptional(library, index: index);
    }

    // The indexer, then a null check that skips the draw. An empty slot is recorded. A bad index
    // or a null library throws, as the indexer does.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static LibraryImage? OptionalSlot(CustomImageLibrary? library, int index)
    {
        if (library is null || (uint)index >= (uint)library.Count)
        {
            return MissingRequired(library, index, child: false);
        }

        LibraryImage? image = library.Get(index);
        if (image is not null)
        {
            return image;
        }

        _ = Describe(library, index, skipped: true, child: false, needMessage: false);
        return null;
    }

    // A child of an ImageNode. A null child throws, as the direct call does.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static LibraryImage RequiredChild(LibraryImage? image, int index)
        => image ?? MissingRequired(library: null, index: index, child: true);

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static LibraryImage MissingRequired(CustomImageLibrary? library, int index, bool child)
        => throw new InvalidOperationException(Describe(library, index, skipped: false, child: child, needMessage: true));

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static LibraryImage? MissingOptional(CustomImageLibrary? library, int index)
    {
        if (library is null)
        {
            throw new InvalidOperationException(Describe(library, index, skipped: false, child: false, needMessage: true));
        }

        _ = Describe(library, index, skipped: true, child: false, needMessage: false);
        return null;
    }

    // The caller is walked once. A repeat with no sink returns before any string work. A child or
    // a null library includes the caller in the key, so two callers at one index are two misses.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string Describe(CustomImageLibrary? library, int index, bool skipped, bool child, bool needMessage)
    {
        bool namesCaller = child || library is null;
        string name = KeyName(library, child: child);
        string? keyCaller = namesCaller ? Caller() : null;
        bool isFirst = !AlreadySeen(name, index: index, caller: keyCaller);
        Action<ImageMiss>? sink = Sink;
        if (!isFirst && sink is null && !needMessage)
        {
            return "";
        }

        string caller = keyCaller ?? Caller();
        string libraryName = LibraryLabel(library, child: child);
        bool isLibraryMissing = library is null && !child;
        string message = Message(caller, libraryName, index, missingLibrary: isLibraryMissing);
        if (isFirst)
        {
            HostLog.Warning(RtlHost.Logger, text: message);
        }

        sink?.Invoke(new ImageMiss(caller, LibraryName: libraryName, Index: index, Skipped: skipped));
        return message;
    }

    private static bool AlreadySeen(string name, int index, string? caller)
    {
        bool namesCaller = caller is not null;
        if (s_hasLast
            && s_lastIndex == index
            && s_lastNamesCaller == namesCaller
            && s_lastName == name
            && (!namesCaller || s_lastCaller == caller))
        {
            return true;
        }

        bool added;
        lock (s_gate)
        {
            added = s_seen.Add(new MissKey(name, index: index, caller: caller));
        }

        s_lastName = name;
        s_lastIndex = index;
        s_lastNamesCaller = namesCaller;
        s_lastCaller = caller ?? "";
        s_hasLast = true;
        return !added;
    }

    private static string KeyName(CustomImageLibrary? library, bool child)
    {
        if (child)
        {
            return "ImageNode";
        }

        if (library is null)
        {
            return "";
        }

        string fileName = library.FileName;
        return fileName.Length == 0 ? library.GetType().Name : fileName;
    }

    private static string LibraryLabel(CustomImageLibrary? library, bool child)
    {
        if (child)
        {
            return "ImageNode";
        }

        if (library is null)
        {
            return "";
        }

        string fileName = library.FileName;
        return fileName.Length == 0 ? library.GetType().Name : Path.GetFileName(fileName);
    }

    private static string Message(string caller, string libraryName, int index, bool missingLibrary)
        => missingLibrary
            ? string.Create(CultureInfo.InvariantCulture, handler: $"{caller} has no image library at index {index}.")
            : string.Create(CultureInfo.InvariantCulture, handler: $"{caller} has no image at index {index} in {libraryName}.");

    private static string Caller()
    {
        StackTrace trace = new(fNeedFileInfo: false);
        for (int i = 0; i < trace.FrameCount; i++)
        {
            MethodBase? method = trace.GetFrame(i)?.GetMethod();
            Type? type = method?.DeclaringType;
            if (method is null || type is null || type == typeof(ImageDraw) || type.DeclaringType == typeof(ImageDraw))
            {
                continue;
            }

            return string.Create(CultureInfo.InvariantCulture, handler: $"{type.Name}.{method.Name}");
        }

        return "unknown";
    }

    // The key holds the file name, or the type name when the file name is empty. It holds the
    // caller only for a node child or a null library. It does not hold the library.
    private readonly struct MissKey : IEquatable<MissKey>
    {
        private readonly string _name;
        private readonly int _index;
        private readonly string? _caller;

        internal MissKey(string name, int index, string? caller)
        {
            _name = name;
            _index = index;
            _caller = caller;
        }

        public bool Equals(MissKey other)
            => _index == other._index
                && _name == other._name
                && _caller == other._caller;

        public override bool Equals(object? obj) => obj is MissKey other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(_name, value2: _index, value3: _caller);
    }
}

// One recorded miss. The sink receives one. Tests keep the list.
internal readonly record struct ImageMiss(string Caller, string LibraryName, int Index, bool Skipped);
