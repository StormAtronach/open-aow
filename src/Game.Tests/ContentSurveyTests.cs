using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Rtl.Localize;
using Xunit.Abstractions;

namespace Aow.Game.Tests;

// Issue 619. Names the glyphs shipped text asks for and the fonts do not have.
// It does not fail when the shipped game itself lacks a glyph. A second pass stays the same.
[Collection("Engine")]
public sealed class ContentSurveyTests(ITestOutputHelper output)
{
    [InstalledFact("Int/Fonts/Age10.ILB", "Dict/AoW.mld")]
    public void ShippedTextNamesTheGlyphsTheBodyFontLacks()
    {
        string root = InstalledGamePaths.Root;
        string previousBase = ImageLibraries.BaseImageLibraryPath;
        (LookupBlendTableCollection100 AlphaBlendTable, LookupBlendTableCollection100 IntensityBlendTable, LookupBlendTableCollection100 BrightenBlendTable, LookupBlendTableCollection100 ShadowBlendTable, LookupBlendTableCollection100 LinearAlphaBlendTable) previousTables = (GraphicsState.AlphaBlendTable, GraphicsState.IntensityBlendTable, GraphicsState.BrightenBlendTable, GraphicsState.ShadowBlendTable, GraphicsState.LinearAlphaBlendTable);
        try
        {
            (GraphicsState.AlphaBlendTable, GraphicsState.IntensityBlendTable, GraphicsState.BrightenBlendTable, GraphicsState.ShadowBlendTable, GraphicsState.LinearAlphaBlendTable) =
                (new(), new(), new(), new(), new());
            GraphicsState.InitializeBlendTables(5, count: 31);
            ImageLibraries.BaseImageLibraryPath = root + Path.DirectorySeparatorChar;
            using IDisposable imageClasses = ImageClassListRestore.Replace([]);
            ImageLibraries.RegisterLibraryImageClasses([
                LibraryImageClass.Of<Picture08>(), LibraryImageClass.Of<RleSprite08>(),
                LibraryImageClass.Of<Picture16>(), LibraryImageClass.Of<TransparentPicture16>(),
                LibraryImageClass.Of<RleSprite16>(), LibraryImageClass.Of<TransparentRleSprite16>(),
                LibraryImageClass.Of<Shadow>(), LibraryImageClass.Of<ImageNode>(), LibraryImageClass.Of<Sprite16>()]);
            ReportFonts(root, output);
            string[] first = WalkText(root, output, report: true);
            string[] second = WalkText(root, output, report: false);
            Assert.Equal(first, second);
            ReportFiles(root, output);
        }
        finally
        {
            RestoreSteps.Run(
                static _ => { },
                ("image path", () => ImageLibraries.BaseImageLibraryPath = previousBase),
                ("blend tables", () => BlendTableRestore.Restore(previousTables)));
        }
    }

    private static void ReportFonts(string root, ITestOutputHelper output)
    {
        string[] relatives = ["Int/Fonts/Age8.ILB", "Int/Fonts/Age10.ILB", "Int/Fonts/Age10b.ILB", "Int/Fonts/Age16s.ILB", "INT/Fonts/Age10tb.ILB"];
        foreach (string relative in relatives)
        {
            string path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path))
            {
                output.WriteLine("font absent " + relative);
                continue;
            }

            ImageLibraryFont font = new(null!);
            try
            {
                font.LoadFromFile(path);
                int present = 0;
                for (int code = 0; code < 256; code++)
                {
                    if (font.GetSafe(code) is not null)
                    {
                        present++;
                    }
                }

                bool space = font.GetSafe(32) is not null;
                string missingAscii = "";
                for (int code = 32; code <= 126; code++)
                {
                    if (font.GetSafe(code) is null)
                    {
                        missingAscii += " " + code.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    }
                }

                string line = $"{Path.GetFileName(path)} glyphs {present} space {(space ? "present" : "absent")} missing-ascii{missingAscii}";
                output.WriteLine(line);
                ContentSurveyLog.Line(line);
            }
            finally
            {
                font.Dispose();
            }
        }
    }

    private static string[] WalkText(string root, ITestOutputHelper output, bool report)
    {
        string age10 = Path.Combine(root, "Int", "Fonts", "Age10.ILB");
        string age8 = Path.Combine(root, "Int", "Fonts", "Age8.ILB");
        ImageLibraryFont body = new(null!);
        ImageLibraryFont small = new(null!);
        try
        {
            body.LoadFromFile(age10);
            if (File.Exists(age8))
            {
                small.LoadFromFile(age8);
            }

            Dictionary<string, int> counts = [with(StringComparer.Ordinal)];
            Dictionary<string, string> places = [with(StringComparer.Ordinal)];
            string[] relatives = ["Dict/AoW.mld", "Dict/AoWEd.mld", "Dict/Campaign.mld", "Dict/CampMaps.mld", "Dict/CustMaps.mld", "Dict/ResStr.mld"];
            foreach (string relative in relatives)
            {
                string path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(path))
                {
                    if (report)
                    {
                        output.WriteLine("mld absent " + relative);
                        ContentSurveyLog.Line("mld absent " + relative);
                    }

                    continue;
                }

                MldDictionary dictionary = new();
                dictionary.Open(path);
                if (report)
                {
                    for (int i = 0; i < dictionary.Languages.Count; i++)
                    {
                        MldLanguage language = dictionary.Languages[i];
                        string languageLine = $"{Path.GetFileName(path)} language {i + 1} {language.IsoLanguage} {language.EnglishName}";
                        output.WriteLine(languageLine);
                        ContentSurveyLog.Line(languageLine);
                    }
                }

                foreach (MldEntry entry in dictionary.Entries)
                {
                    Note(body, fontName: "Age10.ILB", text: entry.Native, place: Place(path, language: "source", entry.Native), counts: counts, places: places);
                    if (small.Count != 0)
                    {
                        Note(small, fontName: "Age8.ILB", text: entry.Native, place: Place(path, language: "source", entry.Native), counts: counts, places: places);
                    }

                    for (int i = 0; i < entry.Translations.Count; i++)
                    {
                        string language = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                        Note(body, fontName: "Age10.ILB", text: entry.Translations[i], place: Place(path, language: language, entry.Native), counts: counts, places: places);
                        if (small.Count != 0)
                        {
                            Note(small, fontName: "Age8.ILB", text: entry.Translations[i], place: Place(path, language: language, entry.Native), counts: counts, places: places);
                        }
                    }
                }
            }

            string[] lines = [.. counts.Keys.Order(StringComparer.Ordinal).Select(key => key + " " + counts[key] + " " + places[key])];
            if (report)
            {
                string summary = lines.Length == 0 ? "no missing glyphs in the surveyed text" : "missing glyphs " + lines.Length.ToString(System.Globalization.CultureInfo.InvariantCulture);
                output.WriteLine(summary);
                ContentSurveyLog.Line(summary);
                foreach (string line in lines)
                {
                    output.WriteLine(line);
                    ContentSurveyLog.Line(line);
                }
            }

            return lines;
        }
        finally
        {
            body.Dispose();
            small.Dispose();
        }
    }

    private static void Note(ImageLibraryFont font, string fontName, string text, string place, Dictionary<string, int> counts, Dictionary<string, string> places)
    {
        foreach (char character in text)
        {
            int code = Cp1252.Byte(character);
            // A missing space is the 5 pixel gap, so the survey does not name it.
            if (code == 32 || font.GetSafe(code) is not null)
            {
                continue;
            }

            string key = string.Create(System.Globalization.CultureInfo.InvariantCulture, handler: $"{fontName} U+{(int)Cp1252.Char((byte)code):X4} code {code}");
            if (counts.TryGetValue(key, out int count))
            {
                counts[key] = count + 1;
            }
            else
            {
                counts[key] = 1;
                places[key] = place;
            }
        }
    }

    private static string Place(string path, string language, string native)
    {
        string sample = native.Length <= 40 ? native : native[..40];
        Span<char> chars = stackalloc char[sample.Length];
        for (int i = 0; i < sample.Length; i++)
        {
            chars[i] = char.IsControl(sample[i]) ? '?' : sample[i];
        }

        return Path.GetFileName(path) + " " + language + " " + new string(chars);
    }

    private static void ReportFiles(string root, ITestOutputHelper output)
    {
        ReportFolder(Path.Combine(root, "Songs"), pattern: "*.*", output);
        ReportFolder(Path.Combine(root, "Scenario"), pattern: "*.hsm", output);
        ReportFolder(Path.Combine(root, "Scenario", "Campaign"), pattern: "*.hsm", output);
        ReportFolder(Path.Combine(root, "Scenario", "Custom"), pattern: "*.hsm", output);
        string published = TestData.MapsDirectory ?? "";
        string publishedLine = "published maps " + (published.Length == 0 || !Directory.Exists(published) ? "absent" : Directory.EnumerateFiles(published, searchPattern: "*.hsm").Count().ToString(System.Globalization.CultureInfo.InvariantCulture));
        output.WriteLine(publishedLine);
        ContentSurveyLog.Line(publishedLine);
    }

    private static void ReportFolder(string path, string pattern, ITestOutputHelper output)
    {
        if (!Directory.Exists(path))
        {
            output.WriteLine(path + " absent");
            ContentSurveyLog.Line(path + " absent");
            return;
        }

        int count = Directory.EnumerateFiles(path, searchPattern: pattern, searchOption: SearchOption.TopDirectoryOnly).Count();
        string line = path + " " + count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        output.WriteLine(line);
        ContentSurveyLog.Line(line);
    }
}
