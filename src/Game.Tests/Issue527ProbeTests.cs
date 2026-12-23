using Aow.Engine.Storage;

namespace Aow.Game.Tests;

public sealed class Issue527ProbeTests
{
    [Fact]
    public void CompressionAndFileDateFactsMatchTheDelphiRecording()
    {
        string[] lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Probes", "issue-527.txt"));
        Dictionary<string, string> facts = lines[..^1].ToDictionary(line => line.Split(' ', count: 2)[0], elementSelector: line => line.Split(' ', count: 2)[1], comparer: StringComparer.Ordinal);
        Assert.Equal(lines.Length - 1, int.Parse(lines[^1].Split(' ', count: 2)[1]));

        using (CompressStream compressed = new())
        {
            using MemoryStream input = new([1, 2, 3]);
            compressed.LoadFromStream(input);
            Assert.Equal(int.Parse(facts["short_3_size"]), compressed.Length);
            Assert.Equal(int.Parse(facts["short_3_position"]), compressed.Position);
            for (int i = 0; i < compressed.Length; i++)
            {
                Assert.Equal(int.Parse(facts[$"short_3_byte_{i}"]), compressed.ToArray()[i]);
            }
        }

        byte[] stored = Convert.FromHexString(facts["stored_hex"]);
        byte[] cut = stored[..int.Parse(facts["cut_input_size"])];
        using (CompressStream compressed = new())
        {
            using MemoryStream input = new(cut);
            if (facts.TryGetValue("cut_zlib_error", out string? error))
            {
                _ = Assert.Throws<InvalidDataException>(() => compressed.LoadFromStream(input));
                Assert.Equal("EZDecompressionError", error);
            }
            else
            {
                compressed.LoadFromStream(input);
                Assert.Equal(int.Parse(facts["cut_zlib_size"]), compressed.Length);
                Assert.Equal(int.Parse(facts["cut_zlib_position"]), compressed.Position);
                if (compressed.Length > 0)
                {
                    byte[] payload = compressed.ToArray();
                    Assert.Equal(int.Parse(facts["cut_zlib_first"]), payload[0]);
                    Assert.Equal(int.Parse(facts["cut_zlib_last"]), payload[^1]);
                }
            }
        }

        foreach ((string label, string value) in facts.Where(pair => pair.Key.StartsWith("filedate_", comparisonType: StringComparison.Ordinal)))
        {
            string[] parts = label.Split('_');
            int second = int.Parse(parts[1]);
            int millisecond = int.Parse(parts[2]);
            DateTime time = new(2024, 2, 29, 12, 34, second, millisecond);
            Assert.Equal(int.Parse(value), DelphiDateTime.FileDate(time));
        }
    }
}
