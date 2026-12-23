using System.Buffers.Binary;
using System.Text;
using Aow.Rtl.Localize;

namespace Aow.Rtl.Tests;

// Issue 631. One mapping turns a saved language into a dictionary column, and both ways open the same text.
public sealed class LanguageColumnTests
{
    [Fact]
    public void FiveLanguagesOpenTheSameTextFromTheSettingAndFromTheColumn()
    {
        using ProbeDirectory probe = new();
        string path = Path.Combine(probe.Root, "known.mld");
        WriteKnown(path);
        (int Setting, string Text)[] languages =
        [
            (1, "english"),
            (2, "german"),
            (3, "french"),
            (4, "spanish-column"),
            (5, "italian-column")
        ];
        foreach ((int setting, string text) in languages)
        {
            MemorySettingsStore settings = new();
            settings.Write(LocalizationRuntime.LanguageKey, value: setting);
            int fromSetting = LocalizationRuntime.ReadLanguage(settings);
            int fromColumn = LocalizationLanguage.Column(setting);
            Assert.Equal(fromColumn, fromSetting);
            Assert.Equal(text, Opened(path, language: fromSetting));
            Assert.Equal(text, Opened(path, language: fromColumn));
        }

        Assert.Equal("spanish-column", MapText(path, language: LocalizationLanguage.Column(LocalizationLanguage.FromTag("es"))));
        Assert.Equal("italian-column", MapText(path, language: LocalizationLanguage.Column(LocalizationLanguage.FromTag("it"))));
        Assert.Equal("english", MapText(path, language: LocalizationLanguage.Column(LocalizationLanguage.FromTag("en"))));
        Assert.Equal("german", MapText(path, language: LocalizationLanguage.Column(LocalizationLanguage.FromTag("de-DE"))));
        Assert.Equal("french", MapText(path, language: LocalizationLanguage.Column(LocalizationLanguage.FromTag("fr_FR"))));
        Assert.Equal(1, LocalizationRuntime.ReadLanguage(null));
        Assert.Equal(-1, LocalizationLanguage.Column(0));
    }

    private static string Opened(string path, int language)
    {
        MldDictionary dictionary = new();
        dictionary.SetLanguage(language);
        dictionary.Open(path);
        try
        {
            return dictionary.Translate("known");
        }
        finally
        {
            dictionary.Close();
        }
    }

    private static string MapText(string path, int language)
    {
        using IvBinaryDictionary dictionary = new() { FileName = path };
        dictionary.SetLanguage(language);
        dictionary.Open();
        return dictionary.Translate("known");
    }

    private static void WriteKnown(string path)
    {
        using FileStream stream = File.Create(path);
        using BinaryWriter writer = new(stream);
        byte[] header = new byte[42];
        "MLD\x03"u8.CopyTo(header);
        header[4] = 1;
        header[5] = 1;
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(12), value: 6);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(14), value: 42);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(18), value: 1);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(20), value: 198);
        writer.Write(header);
        for (ushort language = 0; language < 6; language++)
        {
            writer.Write((ushort)26);
            writer.Write(language);
            writer.Write("en"u8);
            writer.Write((ushort)1);
            writer.Write("US"u8);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((ushort)1252);
            writer.Write((byte)0);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((byte)0);
        }

        void Text(string value)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(value);
            writer.Write((ushort)bytes.Length);
            writer.Write(bytes);
        }

        Text("known");
        Text("english");
        Text("german");
        Text("french");
        Text("italian-column");
        Text("spanish-column");
    }
}
