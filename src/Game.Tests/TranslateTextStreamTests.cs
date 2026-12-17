using System.Buffers.Binary;
using System.Text;
using Aow.Engine.Storage;
using Aow.Formats;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Draw.Images;
using Aow.Game.Saves;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.World.Map;
using Aow.Platform;
using Aow.Rtl.Localize;

namespace Aow.Game.Tests;

// Army.PAS:5614. A list translation is joined on <eol>, looked up, and split on <eol> or a line feed.
[Collection("Engine")]
[EngineState]
public sealed class TranslateTextStreamTests
{
    [Fact]
    public void AJoinedListSplitsOnTheEndOfLineMark()
        => Assert.Equal(["a", "b"], Split(translation: "a<eol>b"));

    // The line feed is the last character. The port used to read one past the end and throw.
    [Fact]
    public void ListTranslationEndingWithALineFeedStaysInsideTheString()
        => Assert.Equal(["a", "b"], Split(translation: "a<eol>b\n"));

    // Release.mld entry 778, Italian column, ends with a carriage return and a line feed.
    [Fact]
    public void ListTranslationEndingWithCarriageReturnAndLineFeedDropsTheCarriageReturn()
        => Assert.Equal(["a", "b"], Split(translation: "a<eol>b\r\n"));

    // Release.mld entries 313 (German and Spanish) and 763 (Spanish) have this shape in the middle.
    [Fact]
    public void CarriageReturnBeforeALineFeedInTheMiddleIsDropped()
        => Assert.Equal(["a", "b"], Split(translation: "a\r\nb"));

    [Fact]
    public void CarriageReturnAfterALineFeedInTheMiddleIsDropped()
        => Assert.Equal(["a", "b"], Split(translation: "a\n\rb"));

    // A line feed and every carriage return directly beside it are one break.
    [Fact]
    public void EveryCarriageReturnBeforeALineFeedIsOneBreak()
        => Assert.Equal(["a", "b"], Split(translation: "a\r\r\nb"));

    [Fact]
    public void EveryCarriageReturnAfterALineFeedIsOneBreak()
        => Assert.Equal(["a", "b"], Split(translation: "a\n\r\rb"));

    [Fact]
    public void CarriageReturnsAfterAFinalLineFeedAreOneBreak()
    {
        Assert.Equal(["a"], Split(translation: "a\n\r\r"));
        Assert.Equal(["a"], Split(translation: "a\n\r"));
    }

    // A carriage return that touches no line feed stays. The <eol> branch does not drop one.
    [Fact]
    public void ALoneCarriageReturnStaysInTheTranslatedList()
    {
        Assert.Equal(["a\rb"], Split(translation: "a\rb"));
        Assert.Equal(["a\r", "b"], Split(translation: "a\r<eol>b"));
    }

    // IvCustomTranslator.Split. A Memo Items list is joined on <eol> and the dictionary returns a different string.
    [Fact]
    public void AMemoItemsListDropsACarriageReturnBeforeALineFeed()
        => Assert.Equal(["a", "b"], MemoSplit(translated: "a\r\nb"));

    [Fact]
    public void AMemoItemsListDropsACarriageReturnAfterALineFeed()
        => Assert.Equal(["a", "b"], MemoSplit(translated: "a\n\rb"));

    [Fact]
    public void AMemoItemsListDropsEveryCarriageReturnBeforeALineFeed()
        => Assert.Equal(["a", "b"], MemoSplit(translated: "a\r\r\nb"));

    [Fact]
    public void AMemoItemsListDropsEveryCarriageReturnAfterALineFeed()
        => Assert.Equal(["a", "b"], MemoSplit(translated: "a\n\r\rb"));

    [Fact]
    public void AMemoItemsListDropsCarriageReturnsAfterAFinalLineFeed()
    {
        Assert.Equal(["a"], MemoSplit(translated: "a\n\r"));
        Assert.Equal(["a"], MemoSplit(translated: "a\n\r\r"));
    }

    [Fact]
    public void AMemoItemsListKeepsACarriageReturnThatDoesNotTouchALineFeed()
    {
        Assert.Equal(["a\rb"], MemoSplit(translated: "a\rb"));
        Assert.Equal(["a\r", "b"], MemoSplit(translated: "a\r<eol>b"));
    }

    // Every installed dictionary, every language column. The game pack reaches the line-feed
    // branch for Release.mld 313 (German, Spanish), 763 (Spanish) and 778 (Italian).
    [InstalledDictionaryFact("Release.mld", "ResStr.mld", "AoW.mld", "Campaign.mld", "CampMaps.mld", "CustMaps.mld", "AoWSetup.mld", "AoWEd.mld")]
    public void InstalledDictionaryLineFeedsDropTheAdjacentCarriageReturn()
    {
        using InstalledFiles files = new();
        string[] names = ["Release.mld", "ResStr.mld", "AoW.mld", "Campaign.mld", "CampMaps.mld", "CustMaps.mld", "AoWSetup.mld", "AoWEd.mld"];
        foreach (string name in names)
        {
            MldDictionary dictionary = new();
            dictionary.Open(Path.Combine(InstalledSave.Root, "Dict", name));
            try
            {
                Assert.True(dictionary.IsOpen, userMessage: name);
                foreach (MldEntry entry in dictionary.Entries)
                {
                    for (int language = 0; language < entry.Translations.Count; language++)
                    {
                        string column = entry.Translations[language];
                        string returned = column.Length == 0 ? entry.Native : column;
                        if (!returned.Contains('\n'))
                        {
                            continue;
                        }

                        string label = $"{name} #{entry.Index} column {language + 1}";
                        IReadOnlyList<string> lines = Split(returned);
                        int lineCount = PortLines(returned).Count;
                        Assert.True(condition: lines.Count == lineCount, userMessage: $"{label} lines {lines.Count} expected {lineCount}");
                        Assert.NotEmpty(lines);
                        foreach (string line in lines)
                        {
                            Assert.True(condition: !line.Contains('\r'), userMessage: label);
                            Assert.True(condition: !line.Contains('\n'), userMessage: label);
                        }
                    }
                }
            }
            finally
            {
                dictionary.Close();
            }
        }
    }

    // The installed scenario set, with the registry language on Italian, loads through
    // GamePack.MainPersist and Release.mld. Entry 778 is the realm overview list.
    // The lines are the ones the port gives. A TextControl item after that entry is translated too.
    [InstalledManifestFact]
    public void ItalianGamePackLoadSplitsEntry778WithoutATrailingCarriageReturn()
    {
        using ItalianPack pack = new();
        MldDictionary dictionary = new();
        dictionary.Open(Path.Combine(InstalledSave.Root, "Dict", "Release.mld"));
        try
        {
            MldEntry entry = dictionary.Entries.Single(candidate => candidate.Index == 778);
            Assert.StartsWith(expectedStartString: "The Realm Overview Floater", actualString: entry.Native);
            string italian = entry.Translations[3];
            Assert.EndsWith(expectedEndString: "\r\n", actualString: italian);
            List<string> expected = PortLines(italian);
            TextControl texts = pack.Engine.GamePack.TextControl;
            int realm = -1;
            for (int index = 0; index < texts.Count; index++)
            {
                TextControlItem candidate = texts[index];
                if (candidate.Text.Count > 0 && candidate.Text[0] == "Il riquadro Riepilogo regno")
                {
                    Assert.Equal(-1, realm);
                    realm = index;
                }
            }

            Assert.True(condition: realm >= 0, userMessage: "Entry 778 is not in the loaded text control.");
            Assert.Equal(expected, LinesOf(texts[realm].Text));
            Assert.True(condition: TranslatedItemFollows(texts, dictionary, start: realm), userMessage: "No TextControl item after entry 778 holds a translated list.");
        }
        finally
        {
            dictionary.Close();
        }
    }

    // The fixture changes host globals before the load. A thrown load puts them back.
    // The pack setup creates an engine on the installed root, so the gate is the manifest.
    [InstalledManifestFact]
    public void AFailedPackLoadRestoresTheHostGlobals()
    {
        IFileSystem files = RtlHost.Files;
        ISettingsStore? settings = RtlHost.Settings;
        string executable = LegacyApplication.Application.ExeName;
        string currentDirectory = Directory.GetCurrentDirectory();
        string imagePath = ImageLibraries.BaseImageLibraryPath;
        string soundPath = AudioHost.BaseSoundEnginePath;
        string localization = LocalizationRuntime.StartupDirectory;
        StrategicMap? globalMap = EngineFixture.GlobalMap;
        GamePack? globalPack = EngineFixture.GlobalPack;
        CombatMap? globalCombat = EngineFixture.GlobalCombatMap;
        StrategicMap? engineMap = EngineFixture.Engine.StrategicMap;
        GamePack? enginePack = EngineFixture.Engine.GamePack;
        CombatMap? engineCombat = EngineFixture.Engine.CombatMap;
        string missing = Path.Combine(InstalledSave.Root, "Release", "g526-missing.hss");
        _ = Assert.Throws<GameFileErrorException>(() =>
        {
            using ItalianPack pack = new(missing);
        });
        Assert.Same(files, RtlHost.Files);
        Assert.Same(settings, RtlHost.Settings);
        Assert.Equal(executable, LegacyApplication.Application.ExeName);
        Assert.Equal(currentDirectory, Directory.GetCurrentDirectory());
        Assert.Equal(imagePath, ImageLibraries.BaseImageLibraryPath);
        Assert.Equal(soundPath, AudioHost.BaseSoundEnginePath);
        Assert.Equal(localization, LocalizationRuntime.StartupDirectory);
        Assert.Same(globalMap, EngineFixture.GlobalMap);
        Assert.Same(globalPack, EngineFixture.GlobalPack);
        Assert.Same(globalCombat, EngineFixture.GlobalCombatMap);
        Assert.Same(engineMap, EngineFixture.Engine.StrategicMap);
        Assert.Same(enginePack, EngineFixture.Engine.GamePack);
        Assert.Same(engineCombat, EngineFixture.Engine.CombatMap);
    }

    // A plain dictionary returns its source, so the one source line is the text under test.
    private static List<string> Split(string translation)
    {
        TranslateTextStream translator = new(EngineFixture.Engine);
        using IvDictionary dictionary = new();
        translator.FDictionary = dictionary;
        using DelphiStringList lines = [];
        _ = lines.Add(translation);
        translator.TranslateStrings(lines);
        return [.. lines];
    }

    // The form translator writes Split back only when the lookup differs from the joined source.
    private static List<string> MemoSplit(string translated)
    {
        using Memo memo = new(owner: null);
        _ = memo.Items.Add("source");
        using MemoryStream stream = new();
        using (BinaryWriter writer = new(stream, encoding: Encoding.ASCII, leaveOpen: true))
        {
            WriteDictionary(writer, source: "source", translated: translated);
        }

        stream.Position = 0;
        MldDictionary dictionary = new();
        dictionary.Read(stream);
        using IvCustomTranslator translator = new(memo) { Dictionary = dictionary, Language = 1 };
        translator.TargetsData.Add(new TranslationTarget("", PropertyName: "Items"));
        translator.Translate(memo);
        return LinesOf(memo.Items);
    }

    private static void WriteDictionary(BinaryWriter writer, string source, string translated)
    {
        byte[] header = new byte[42];
        "MLD\x03"u8.CopyTo(header);
        header[4] = header[5] = header[6] = 1;
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(12), value: 3);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(14), value: 42);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(18), value: 1);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(20), value: 120);
        writer.Write(header);
        for (ushort language = 0; language < 3; language++)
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

        Text(source);
        Text("");
        Text("");
        Text(translated);
        Text("");
    }

    // The same break the port uses, written out here so the installed counts are not the method under test.
    private static List<string> PortLines(string source)
    {
        string text = source;
        List<string> lines = [];
        while (!DelphiStrings.IsEmpty(text))
        {
            int endOfLine = DelphiStrings.Pos(needle: "<eol>", haystack: text);
            int lineFeed = DelphiStrings.Pos(needle: "\n", haystack: text);
            if ((endOfLine < lineFeed || lineFeed == 0) && endOfLine != 0)
            {
                lines.Add(DelphiStrings.Copy(text, index: 1, count: endOfLine - 1));
                text = DelphiStrings.Copy(text, index: endOfLine + 5, count: text.Length - endOfLine - 4);
            }
            else if ((lineFeed < endOfLine || endOfLine == 0) && lineFeed != 0)
            {
                int lineLength = lineFeed - 1;
                while (lineLength > 0 && text[lineLength - 1] == '\r')
                {
                    lineLength -= 1;
                }

                int next = lineFeed + 1;
                while (next <= text.Length && text[next - 1] == '\r')
                {
                    next += 1;
                }

                lines.Add(DelphiStrings.Copy(text, index: 1, count: lineLength));
                text = DelphiStrings.Copy(text, index: next, count: text.Length - next + 1);
            }
            else
            {
                lines.Add(text);
                text = "";
            }
        }

        return lines;
    }

    private static List<string> LinesOf(DelphiStringCollection lines)
    {
        List<string> copy = [];
        for (int index = 0; index < lines.Count; index++)
        {
            copy.Add(lines[index]);
        }

        return copy;
    }

    private static bool TranslatedItemFollows(TextControl texts, MldDictionary dictionary, int start)
    {
        for (int index = start + 1; index < texts.Count; index++)
        {
            List<string> actual = LinesOf(texts[index].Text);
            if (actual.Count < 2)
            {
                continue;
            }

            foreach (MldEntry entry in dictionary.Entries)
            {
                if (entry.Translations.Count < 4)
                {
                    continue;
                }

                string italian = entry.Translations[3];
                string returned = italian.Length == 0 ? entry.Native : italian;
                List<string> translated = PortLines(returned);
                List<string> native = PortLines(entry.Native);
                if (translated.Count < 2 || Same(translated, native) || !Same(actual, translated))
                {
                    continue;
                }

                return true;
            }
        }

        return false;
    }

    private static bool Same(List<string> left, List<string> right)
        => left.Count == right.Count && left.SequenceEqual(right);

    private sealed class InstalledFiles : IDisposable
    {
        private readonly IFileSystem _files = RtlHost.Files;
        private readonly string _user = Directory.CreateTempSubdirectory("openaow-g526-dict-").FullName;
        private readonly InstalledGameGuard _guard = new(InstalledSave.Root);

        public InstalledFiles()
            => RtlHost.Files = new LayeredFileSystem(InstalledSave.Root, userDirectory: _user);

        public void Dispose()
        {
            try
            {
                _guard.Verify();
            }
            finally
            {
                RtlHost.Files = _files;
                Directory.Delete(_user, recursive: true);
            }
        }
    }

    private sealed class ItalianPack : IDisposable
    {
        private readonly IFileSystem _files;
        private readonly ISettingsStore? _settings;
        private readonly string _executable;
        private readonly string _imagePath;
        private readonly string _soundPath;
        private readonly string _localization;
        private readonly string _currentDirectory;
        private readonly StrategicMap? _globalMap;
        private readonly GamePack? _globalPack;
        private readonly CombatMap? _globalCombat;
        private readonly StrategicMap? _engineMap;
        private readonly GamePack? _enginePack;
        private readonly CombatMap? _engineCombat;
        private readonly string _user;
        private readonly InstalledGameGuard _guard;
        private readonly GameEngine? _engine;

        public ItalianPack(string? scenarioSet = null)
        {
            _files = RtlHost.Files;
            _settings = RtlHost.Settings;
            _executable = LegacyApplication.Application.ExeName;
            _imagePath = ImageLibraries.BaseImageLibraryPath;
            _soundPath = AudioHost.BaseSoundEnginePath;
            _localization = LocalizationRuntime.StartupDirectory;
            _currentDirectory = Directory.GetCurrentDirectory();
            _globalMap = EngineFixture.GlobalMap;
            _globalPack = EngineFixture.GlobalPack;
            _globalCombat = EngineFixture.GlobalCombatMap;
            _engineMap = EngineFixture.Engine.StrategicMap;
            _enginePack = EngineFixture.Engine.GamePack;
            _engineCombat = EngineFixture.Engine.CombatMap;
            _user = Directory.CreateTempSubdirectory("openaow-g526-pack-").FullName;
            _guard = new InstalledGameGuard(InstalledSave.Root);
            try
            {
                LayeredFileSystem layered = new(InstalledSave.Root, userDirectory: _user);
                _ = layered.SetCurrentDirectory(InstalledSave.Root);
                RtlHost.Files = layered;
                RtlHost.Settings = new MemorySettingsStore();
                LegacyApplication.Application.ExeName = Path.Combine(InstalledSave.Root, "AoW.exe");
                Startup.InitializeAll();
                _engine = Startup.CreateEngine(PlayerInput.Unattended);
                CombatClasses.Register(_engine);
                _engine.Registry.SetLanguage(GameSettings.Language.Italian);
                _engine.Registry.SetAutoSave(false);
                string hss = scenarioSet ?? Path.Combine(InstalledSave.Root, "Release", "Release.hss");
                _engine.LoadHss(hss, edit: false, progress: null, profile: GameProfile.ScenarioSet);
            }
            catch
            {
                Release();
                throw;
            }
        }

        public GameEngine Engine => _engine ?? throw new InvalidOperationException("The scenario set is not loaded.");

        public void Dispose() => Release();

        private void Release()
        {
            try
            {
                _engine?.Dispose();
                _guard.Verify();
            }
            finally
            {
                Directory.SetCurrentDirectory(_currentDirectory);
                RtlHost.Files = _files;
                RtlHost.Settings = _settings;
                LegacyApplication.Application.ExeName = _executable;
                ImageLibraries.BaseImageLibraryPath = _imagePath;
                AudioHost.BaseSoundEnginePath = _soundPath;
                LocalizationRuntime.StartupDirectory = _localization;
                EngineFixture.Engine.StrategicMap = _engineMap!;
                StrategicMap.Current = _globalMap!;
                EngineFixture.Engine.GamePack = _enginePack!;
                GamePack.Current = _globalPack!;
                EngineFixture.Engine.CombatMap = _engineCombat!;
                CombatMap.Current = _globalCombat!;
                Directory.Delete(_user, recursive: true);
            }
        }
    }
}
