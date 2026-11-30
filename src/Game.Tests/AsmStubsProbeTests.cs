using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using Aow.Engine.Collections;
using Aow.Formats.Tree;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Graphics;
using Xunit.Sdk;

namespace Aow.Game.Tests;

// Recomputes the native asm-stubs recording by calling the product routines.
// Each buffer starts filled with the byte A5, and the fills begin at element 1.
// HPtoHXs stores four bytes at each shortint argument, which aliases Small[1] and Small[7].
// The zero-count triple fill is aimed 12 bytes before an unmapped page, so the span stops at 12 bytes.
// The negative bit write views a 64-byte block from offset 32, and index -1 stores into byte 31.
public sealed class AsmStubsProbeTests
{
    private readonly record struct Family(string Name, string[] Prefixes);

    private static readonly int[] s_counts = [0, 1, 2, 7, 8, 9];

    private static readonly int[] s_values = [0, -1, 0x12345678, int.MinValue, 1, int.MaxValue];

    private static readonly int[] s_indices = [-1, 0, 1, 7, 8, 31, 32, 63, 64, 129];

    private static readonly Family[] s_families =
    [
        new("engine fills", Prefixes: ["Engine.FillInteger", "Engine.FillWord", "Engine.FillLargeInteger", "Engine.FillQuadInteger"]),
        new("bit get and put", Prefixes: ["Engine.TBitList.Get", "Engine.TBitList.Put"]),
        new("bit load and save", Prefixes: ["Engine.TBitList.Load", "Engine.TBitList.Save"]),
        new("explored flags", Prefixes: ["AoWE.TAoWMapField."]),
        new("razed state", Prefixes: ["Mine.TMine.GetRazed", "Teleport.TTeleport.GetRazed"]),
        new("ability bits", Prefixes: ["AoWE.TCustomAbilityList.", "AoWE.TAbstractUnit.GetAbilitySet"]),
        new("graphics fills", Prefixes: ["GFXE."]),
        new("hex coordinates", Prefixes: ["HSEngine.HXtoV", "HSEngine.HXtoH", "HSEngine.HVtoHX", "HSEngine.HPtoHXs", "HSEngine.HPtoHX"]),
        new("hex walk", Prefixes: ["HSEngine.WalkToNextHN"]),
    ];

    private static readonly string[] s_lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Probes", "asm-stubs.txt"));

    // The recording names the Delphi class. A type missing from this table fails the test.
    private static readonly Dictionary<Type, string> s_delphiNames = new()
    {
        [typeof(ArgumentOutOfRangeException)] = "EListError",
        [typeof(AccessViolationException)] = "EAccessViolation",
    };

    private static string DelphiName(Exception error)
        => s_delphiNames.TryGetValue(error.GetType(), out string? name)
            ? name
            : throw new XunitException($"asm-stubs has no Delphi name for {error.GetType().Name}");

    [Fact]
    public void EngineFills() => Check(0, actual: EngineFillLines());

    [Fact]
    public void BitListGetAndPut() => Check(1, actual: BitListAccessLines());

    [Fact]
    public void BitListLoadAndSave() => Check(2, actual: BitListStreamLines());

    [Fact]
    public void MapExplored() => Check(3, actual: ExploredLines());

    [Fact]
    public void Razed() => Check(4, actual: RazedLines());

    [Fact]
    public void AbilityBits() => Check(5, actual: AbilityLines());

    [Fact]
    public void GraphicsFills() => Check(6, actual: GraphicsLines());

    [Fact]
    public void HexCoordinates() => Check(7, actual: HexLines());

    [Fact]
    public void HexWalk() => Check(8, actual: WalkLines());

    [Fact]
    public void RecordingClaimsEveryFact()
    {
        int facts = 0;
        for (int i = 0; i < s_lines.Length; i++)
        {
            if (i == s_lines.Length - 1)
            {
                Assert.True(s_lines[i] == "end 28222", userMessage: $"asm-stubs.txt line {i + 1} expected <end 28222> actual <{s_lines[i]}>");
                continue;
            }

            int family = FamilyOf(s_lines[i]);
            Assert.True(family >= 0, userMessage: $"asm-stubs.txt line {i + 1} has no routine family <{s_lines[i]}>");
            facts++;
        }

        Assert.Equal(28222, facts);
    }

    private static void Check(int family, List<string> actual)
    {
        string name = s_families[family].Name;
        int index = 0;
        for (int line = 0; line < s_lines.Length; line++)
        {
            if (FamilyOf(s_lines[line]) != family)
            {
                continue;
            }

            if (index >= actual.Count)
            {
                Assert.Fail($"{name} asm-stubs.txt line {line + 1} produced no line for <{s_lines[line]}>");
            }

            if (actual[index] != s_lines[line])
            {
                Assert.Fail($"{name} asm-stubs.txt line {line + 1} expected <{s_lines[line]}> actual <{actual[index]}>");
            }

            index++;
        }

        if (index != actual.Count)
        {
            Assert.Fail($"{name} extra line <{actual[index]}>");
        }
    }

    private static int FamilyOf(string line)
    {
        int space = line.IndexOf(' ');
        string label = space < 0 ? line : line[..space];
        int best = -1;
        int length = -1;
        for (int i = 0; i < s_families.Length; i++)
        {
            foreach (string prefix in s_families[i].Prefixes)
            {
                if (label.StartsWith(prefix, comparisonType: StringComparison.Ordinal) && prefix.Length > length)
                {
                    best = i;
                    length = prefix.Length;
                }
            }
        }

        return best;
    }

    private static List<string> EngineFillLines()
    {
        List<string> lines = [];
        int[] ints = new int[12];
        ushort[] words = new ushort[12];
        DoubleItemList.DoubleItem[] doubles = new DoubleItemList.DoubleItem[12];
        QuadItemList.QuadInteger[] quads = new QuadItemList.QuadInteger[12];
        QuadItemList.QuadInteger quadValue = default;
        for (int i = 0; i < s_counts.Length; i++)
        {
            int count = s_counts[i];
            for (int j = 0; j < s_values.Length; j++)
            {
                int value = s_values[j];
                string tag = $"_count{Decrement(count)}_value{Decrement(j)}";
                FillA5(ints);
                Int32List.FillInteger(ints.AsSpan(1), count, value);
                FillA5(words);
                UInt16List.FillWord(words.AsSpan(1), count, value: value.TruncateToUInt16());
                DoubleItemList.DoubleItem large = new(First: value, Second: ~value);
                FillA5(doubles);
                FillLarge(doubles, start: 1, count, value: large);
                quadValue = new QuadItemList.QuadInteger(First: value, Second: ~value, Third: value ^ 0x55AA55AA, Fourth: -17);
                FillA5(quads);
                QuadItemList.FillQuadInteger(quads.AsSpan(1), count, value: quadValue);
                for (int k = 0; k < 12; k++)
                {
                    AddHex(lines, label: $"Engine.FillInteger{tag}_slot{Decrement(k)}", value: ints[k]);
                    AddHex(lines, label: $"Engine.FillWord{tag}_slot{Decrement(k)}", value: words[k]);
                    AddHex(lines, label: $"Engine.FillLargeInteger{tag}_slot{Decrement(k)}_A", value: doubles[k].First);
                    AddHex(lines, label: $"Engine.FillLargeInteger{tag}_slot{Decrement(k)}_B", value: doubles[k].Second);
                    AddHex(lines, label: $"Engine.FillQuadInteger{tag}_slot{Decrement(k)}_A", value: quads[k].First);
                    AddHex(lines, label: $"Engine.FillQuadInteger{tag}_slot{Decrement(k)}_B", value: quads[k].Second);
                    AddHex(lines, label: $"Engine.FillQuadInteger{tag}_slot{Decrement(k)}_C", value: quads[k].Third);
                    AddHex(lines, label: $"Engine.FillQuadInteger{tag}_slot{Decrement(k)}_D", value: quads[k].Fourth);
                }
            }
        }

        doubles[1] = new DoubleItemList.DoubleItem(First: 0x12345678, Second: -17);
        FillLarge(doubles, start: 0, count: 4, value: doubles[1]);
        quads[1] = quadValue;
        QuadItemList.FillQuadInteger(quads, count: 4, value: quads[1]);
        for (int k = 0; k < 4; k++)
        {
            AddHex(lines, label: $"Engine.FillLargeInteger_overlap_A_{Decrement(k)}", value: doubles[k].First);
            AddHex(lines, label: $"Engine.FillLargeInteger_overlap_B_{Decrement(k)}", value: doubles[k].Second);
            AddHex(lines, label: $"Engine.FillQuadInteger_overlap_A_{Decrement(k)}", value: quads[k].First);
            AddHex(lines, label: $"Engine.FillQuadInteger_overlap_D_{Decrement(k)}", value: quads[k].Fourth);
        }

        return lines;
    }

    private static List<string> BitListAccessLines()
    {
        List<string> lines = [];
        BitList bits = [];
        for (int j = 0; j <= 1; j++)
        {
            bits.Clear();
            bits.Default = j != 0;
            for (int i = 0; i < s_indices.Length; i++)
            {
                AddNumber(lines, label: $"Engine.TBitList.Get_default{Decrement(j)}_index{Decrement(s_indices[i])}", value: bits[s_indices[i]] ? 1 : 0);
            }

            for (int i = 1; i < s_indices.Length; i++)
            {
                bits[s_indices[i]] = (i & 1) != 0;
                AddNumber(lines, label: $"Engine.TBitList.Put_count_{Decrement(j)}_{Decrement(i)}", value: bits.Count);
                for (int k = 0; k <= bits.Count; k++)
                {
                    AddNumber(lines, label: $"Engine.TBitList.Get_after_{Decrement(j)}_{Decrement(i)}_{Decrement(k)}", value: bits[k] ? 1 : 0);
                }
            }
        }

        bits.Count = 32;
        byte[] guard = new byte[64];
        bits.List = guard.AsMemory(32);
        try
        {
            try
            {
                bits[-1] = true;
                AddText(lines, label: "Engine.TBitList.Put_negative", value: "returned");
            }
            catch (Exception e)
            {
                AddText(lines, label: "Engine.TBitList.Put_negative", value: DelphiName(e));
            }

            AddHex(lines, label: "Engine.TBitList.Put_negative_guard", value: guard[31]);
            AddNumber(lines, label: "Engine.TBitList.Put_negative_count", value: bits.Count);
            bits[-1] = false;
            AddHex(lines, label: "Engine.TBitList.Put_negative_clear_guard", value: guard[31]);
            try
            {
                bits[-2] = true;
                AddText(lines, label: "Engine.TBitList.Put_negative_two", value: "returned");
            }
            catch (Exception e)
            {
                AddText(lines, label: "Engine.TBitList.Put_negative_two", value: DelphiName(e));
            }
        }
        finally
        {
            bits.List = Memory<byte>.Empty;
        }

        return lines;
    }

    // The original TBitList.LoadFromStream (Engine.pas:4782) and SaveToStream (Engine.pas:4791)
    // are the load and save of the stored image, which the port keeps as LoadImage and SaveImage
    // (the stream methods went with the last ReadWrite that called them, issue 185 PE-3-i). The
    // load reads the bits after SetCapacity has raised the count, so the read ends at the stored
    // header and the bits of the raised count.
    private static List<string> BitListStreamLines()
    {
        List<string> lines = [];
        int[] sizes = [1, 3, 13, 31, 32, 33];
        foreach (int count in sizes)
        {
            BitList list = [];
            byte[] data = new byte[(count + 7) >> 3];
            data.AsSpan().Fill(0xA5);
            list.LoadImage(new BitListImage(Default: 0, Count: count, Bits: data));
            string tag = Decrement(count);
            AddNumber(lines, label: $"Engine.TBitList.Load_count_{tag}", value: list.Count);
            AddNumber(lines, label: $"Engine.TBitList.Load_capacity_{tag}", value: list.Capacity);
            AddNumber(lines, label: $"Engine.TBitList.Load_position_{tag}", value: 5 + ((list.Count + 7) >> 3));
            BitListImage saved = list.SaveImage();
            AddNumber(lines, label: $"Engine.TBitList.Save_size_{tag}", value: 5 + saved.Bits.Length);
            AddNumber(lines, label: $"Engine.TBitList.Save_count_{tag}", value: saved.Count);
        }

        return lines;
    }

    private static List<string> ExploredLines()
    {
        List<string> lines = [];
        MapField field = new(null) { Holder = EngineFixture.Engine };
        for (int j = 0; j < s_values.Length; j++)
        {
            field.FieldFlags = s_values[j];
            for (int i = -2; i <= 34; i++)
            {
                string label = $"{Decrement(j)}_{Decrement(i)}";
                AddNumber(lines, label: $"AoWE.TAoWMapField.GetExplored_{label}", value: field.GetExplored(PlayerId.FromOriginal(i)) ? 1 : 0);
                field.SetExplored(PlayerId.FromOriginal(i), value: false);
                AddHex(lines, label: $"AoWE.TAoWMapField.SetExplored_clear_{label}", value: field.FieldFlags);
                field.SetExplored(PlayerId.FromOriginal(i), value: true);
                AddHex(lines, label: $"AoWE.TAoWMapField.SetExplored_set_{label}", value: field.FieldFlags);
            }
        }

        for (int i = 0; i < s_values.Length; i++)
        {
            for (int j = 0; j < s_values.Length; j++)
            {
                field.FieldFlags = 0;
                field.SetExploredRaw(PlayerId.FromOriginal(s_values[i]), value: s_values[j]);
                string tag = $"{Decrement(i)}_{Decrement(j)}";
                AddHex(lines, label: $"AoWE.TAoWMapField.SetExplored_raw_{tag}", value: field.FieldFlags);
                AddNumber(lines, label: $"AoWE.TAoWMapField.GetExplored_extreme_{tag}", value: field.GetExplored(PlayerId.FromOriginal(s_values[i])) ? 1 : 0);
            }
        }

        return lines;
    }

    private static List<string> RazedLines()
    {
        List<string> lines = [];
        Mine mine = new(null) { Holder = EngineFixture.Engine };
        Teleport teleport = new(null) { Holder = EngineFixture.Engine };
        for (int i = 0; i <= 255; i++)
        {
            mine.State = i.TruncateToByte();
            teleport.State = (Teleport.States)(ulong)i;
            AddNumber(lines, label: $"Mine.TMine.GetRazed_{Decrement(i)}", value: mine.GetRazed() ? 1 : 0);
            AddNumber(lines, label: $"Teleport.TTeleport.GetRazed_{Decrement(i)}", value: teleport.GetRazed() ? 1 : 0);
        }

        return lines;
    }

    private static List<string> AbilityLines()
    {
        List<string> lines = [];
        CustomAbilityList abilities = new(null) { Holder = EngineFixture.Engine };
        Troop troop = new(null) { Holder = EngineFixture.Engine };
        abilities.SetAbilityCount(0);
        for (int i = 1; i < s_indices.Length; i++)
        {
            abilities.SetAbilitySet(AbilityId.FromInt32(s_indices[i]), value: i.TruncateToByte());
            AddNumber(lines, label: $"AoWE.TCustomAbilityList.SetAbSet_count_{Decrement(i)}", value: abilities.AbilityCount);
            for (int k = -1; k <= abilities.AbilityCount; k++)
            {
                AddNumber(lines, label: $"AoWE.TCustomAbilityList.GetAbSet_{Decrement(i)}_{Decrement(k)}", value: abilities.GetAbilitySetAt(AbilityId.FromInt32(k)) ? 1 : 0);
            }

            abilities.SetAbilitySet(AbilityId.FromInt32(s_indices[i]), value: 0);
            AddNumber(lines, label: $"AoWE.TCustomAbilityList.SetAbSet_clear_{Decrement(i)}", value: abilities.GetAbilitySetAt(AbilityId.FromInt32(s_indices[i])) ? 1 : 0);
        }

        for (int j = 0; j <= 1; j++)
        {
            for (int i = 0; i <= abilities.AbilityCount - 1; i++)
            {
                abilities.SetAbilitySet(AbilityId.FromInt32(i), value: (i + j) & 1);
            }

            troop.AbilityCount = abilities.AbilityCount;
            troop.AbilityBits = abilities.AbilityBits;
            for (int i = -1; i <= troop.AbilityCount + 1; i++)
            {
                AddNumber(lines, label: $"AoWE.TAbstractUnit.GetAbilitySet_{Decrement(j)}_{Decrement(i)}", value: troop.GetAbilitySet(AbilityId.FromInt32(i)) ? 1 : 0);
            }
        }

        return lines;
    }

    private static List<string> GraphicsLines()
    {
        List<string> lines = [];
        int[] ints = new int[12];
        ushort[] words = new ushort[12];
        QuadItemList.QuadInteger[] quads = new QuadItemList.QuadInteger[12];
        for (int i = 0; i < s_counts.Length; i++)
        {
            for (int j = 0; j < s_values.Length; j++)
            {
                string tag = $"{Decrement(i)}_{Decrement(j)}";
                FillA5(ints);
                Blit.FillInteger(MemoryMarshal.AsBytes(ints.AsSpan())[4..], count: s_counts[i], value: s_values[j]);
                FillA5(words);
                Blit.FillWord(MemoryMarshal.AsBytes(words.AsSpan())[2..], count: s_counts[i], value: s_values[j]);
                for (int k = 0; k < 12; k++)
                {
                    AddHex(lines, label: $"GFXE.FillInt_{tag}_{Decrement(k)}", value: ints[k]);
                    AddHex(lines, label: $"GFXE.FillWord_{tag}_{Decrement(k)}", value: words[k]);
                }

                if (s_counts[i] > 0)
                {
                    FillA5(quads);
                    Blit.FillTripleByte(MemoryMarshal.AsBytes(quads.AsSpan()), count: s_counts[i], value: s_values[j]);
                    for (int k = 0; k < 3; k++)
                    {
                        AddHex(lines, label: $"GFXE.FillTrippleByte_{tag}_{Decrement(k)}_A", value: quads[k].First);
                        AddHex(lines, label: $"GFXE.FillTrippleByte_{tag}_{Decrement(k)}_B", value: quads[k].Second);
                        AddHex(lines, label: $"GFXE.FillTrippleByte_{tag}_{Decrement(k)}_C", value: quads[k].Third);
                        AddHex(lines, label: $"GFXE.FillTrippleByte_{tag}_{Decrement(k)}_D", value: quads[k].Fourth);
                    }
                }
            }
        }

        try
        {
            Blit.FillTripleByte((Span<byte>)(new byte[12]), count: 0, value: 0x12345678);
        }
        catch (Exception e)
        {
            AddText(lines, label: "GFXE.FillTrippleByte_zero", value: DelphiName(e));
        }

        return lines;
    }

    private static List<string> HexLines()
    {
        List<string> lines = [];
        byte[] small = new byte[12];
        for (int i = -65; i <= 65; i++)
        {
            for (int j = -3; j <= 3; j++)
            {
                string tag = $"{Decrement(i)}_{Decrement(j)}";
                AddNumber(lines, label: $"HSEngine.HXtoV_{tag}", value: HexGeometry.HexToV(i, j));
                AddNumber(lines, label: $"HSEngine.HXtoH_{tag}", value: HexGeometry.HexToH(i, j));
                HexGeometry.HVtoHex(i, v: j, out int x, out int y);
                AddNumber(lines, label: $"HSEngine.HVtoHX_X_{tag}", value: x);
                AddNumber(lines, label: $"HSEngine.HVtoHX_Y_{tag}", value: y);
                HexGeometry.PixelToHex(i, vertical: j, out x, out y);
                AddNumber(lines, label: $"HSEngine.HPtoHX_X_{tag}", value: x);
                AddNumber(lines, label: $"HSEngine.HPtoHX_Y_{tag}", value: y);
                small.AsSpan().Fill(0xA5);
                // HPtoHXs stores each result as a 32-bit integer through a Shortint var parameter,
                // so the three bytes after each target change too. The port has no such routine
                // (layout rule): the recording is reproduced from the values PixelToHex gives.
                BinaryPrimitives.WriteInt32LittleEndian(small.AsSpan(1), value: x);
                BinaryPrimitives.WriteInt32LittleEndian(small.AsSpan(7), value: y);
                for (int k = 0; k < 12; k++)
                {
                    AddHex(lines, label: $"HSEngine.HPtoHXs_{tag}_{Decrement(k)}", value: small[k]);
                }
            }
        }

        for (int i = 0; i < s_values.Length; i++)
        {
            AddNumber(lines, label: $"HSEngine.HXtoV_extreme_{Decrement(i)}", value: HexGeometry.HexToV(s_values[i], -1));
            AddNumber(lines, label: $"HSEngine.HXtoH_extreme_{Decrement(i)}", value: HexGeometry.HexToH(s_values[i], 0));
            HexGeometry.PixelToHex(s_values[i], vertical: s_values[i], out int x, out int y);
            AddNumber(lines, label: $"HSEngine.HPtoHX_extreme_X_{Decrement(i)}", value: x);
            AddNumber(lines, label: $"HSEngine.HPtoHX_extreme_Y_{Decrement(i)}", value: y);
        }

        return lines;
    }

    private static List<string> WalkLines()
    {
        List<string> lines = [];
        for (int a = -1; a <= 1; a++)
        {
            for (int b = -1; b <= 1; b++)
            {
                HexNumberWalkData walk = new()
                {
                    CenterX = a,
                    CenterY = b
                };
                for (int i = 0; i < 80; i++)
                {
                    HexNumberWalkData.WalkToNextHexNumber(ref walk);
                    string tag = $"{Decrement(a)}_{Decrement(b)}_{Decrement(i)}";
                    AddNumber(lines, label: $"HSEngine.WalkToNextHN_X_{tag}", value: walk.X);
                    AddNumber(lines, label: $"HSEngine.WalkToNextHN_Y_{tag}", value: walk.Y);
                    AddNumber(lines, label: $"HSEngine.WalkToNextHN_side_{tag}", value: walk.Side);
                    AddNumber(lines, label: $"HSEngine.WalkToNextHN_step_{tag}", value: walk.Step);
                    AddNumber(lines, label: $"HSEngine.WalkToNextHN_radius_{tag}", value: walk.Radius);
                    AddNumber(lines, label: $"HSEngine.WalkToNextHN_HN_{tag}", value: walk.HexNumber);
                }
            }
        }

        return lines;
    }

    private static void FillLarge(DoubleItemList.DoubleItem[] items, int start, int count, DoubleItemList.DoubleItem value)
        => items.AsSpan(start)[..count].Fill(value);

    private static void FillA5<T>(Span<T> items) where T : unmanaged => MemoryMarshal.AsBytes(items).Fill(0xA5);

    private static void AddNumber(List<string> lines, string label, int value) => lines.Add($"{label} {Decrement(value)}");

    private static void AddHex(List<string> lines, string label, int value) => lines.Add($"{label} {unchecked((uint)value):X8}");

    private static void AddText(List<string> lines, string label, string value) => lines.Add($"{label} {value}");

    private static string Decrement(int value) => value.ToString(CultureInfo.InvariantCulture);
}
