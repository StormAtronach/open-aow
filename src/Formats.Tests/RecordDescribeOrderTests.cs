using System.Reflection;
using System.Runtime.InteropServices;

using Aow.Formats.Tree;
using Aow.Rtl;

namespace Aow.Formats.Tests;

/// <summary>
/// Registration describes unique records in ordinal order of the stored name.
/// The structs below are declared in the opposite order.
/// The test reads Describe order from the key order of the catalog's private described
/// dictionary. That holds while dictionary enumeration follows insertion order, which it does on
/// this runtime for a dictionary that sees no removal, and the catalog never removes from it.
/// </summary>
public sealed class RecordDescribeOrderTests
{
    [Fact]
    public void DescribeWalksStoredNamesInOrdinalOrder()
    {
        ReflectionRecordCatalog catalog = new(typeof(ZuluRecord).Assembly);
        string[] names = DescribedNames(catalog);
        string[] sorted = [.. names];
        Array.Sort(sorted, comparer: StringComparer.Ordinal);
        Assert.Equal(sorted, names);
        Assert.True(Array.IndexOf(names, value: "Alpha") < Array.IndexOf(names, value: "Zulu"));
    }

    private static string[] DescribedNames(ReflectionRecordCatalog catalog)
    {
        FieldInfo field = typeof(ReflectionRecordCatalog).GetField(name: "_described", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(message: "The catalog stores no described records.");
        Dictionary<string, RecordTypeInfo> described = (Dictionary<string, RecordTypeInfo>)field.GetValue(catalog)!;
        return [.. described.Keys];
    }

    [StoredLayout, StoredRecord("Zulu")]
    [StructLayout(LayoutKind.Explicit, Size = 4)]
    private readonly struct ZuluRecord
    {
        [FieldOffset(0)]
        public readonly int Value;
    }

    [StoredLayout, StoredRecord("Alpha")]
    [StructLayout(LayoutKind.Explicit, Size = 4)]
    private readonly struct AlphaRecord
    {
        [FieldOffset(0)]
        public readonly int Value;
    }
}
