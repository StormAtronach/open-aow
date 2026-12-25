using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Formats.Json;
using Aow.Formats.Schema;
using Aow.Formats.Tree;
using Aow.Game.Magic.Abilities;
using Aow.Game.Saves;
using Aow.Game.Units;

namespace Aow.Game.Tests;

[Collection("Engine")]
[EngineState]
public sealed class UserLibraryVersionRefusalTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnOldUserLibraryIsLoggedAndNamedToThePlayer(bool heroes)
    {
        string fileName = Path.Combine(EngineFixture.Root, "User", heroes ? "old.oahl" : "old.oail");
        _ = Directory.CreateDirectory(Path.GetDirectoryName(fileName)!);
        File.WriteAllText(fileName, contents: """{"$format":"OpenAoW","$version":11}""");
        Action<FileLogRecord>? previousLog = FileBoundary.Log;
        Action<string> previousMessage = LegacyApplication.MessageHandler;
        List<FileLogRecord> records = [];
        List<string> messages = [];
        EngineObject? manager = null;
        try
        {
            FileBoundary.Log = records.Add;
            LegacyApplication.MessageHandler = messages.Add;
            if (heroes)
            {
                HeroLibraryManager heroManager = new(null) { Holder = EngineFixture.Engine };
                manager = heroManager;
                heroManager.ReadUserLibraries();
            }
            else
            {
                ItemLibraryManager itemManager = new(null) { Holder = EngineFixture.Engine };
                manager = itemManager;
                itemManager.ReadUserLibraries();
            }

            FileLogRecord record = Assert.Single(records);
            // The log holds the game's own form of the path, with backslashes on every system.
            Assert.Equal(fileName, record.Path.Replace('\\', Path.DirectorySeparatorChar));
            Assert.Contains("version 11", record.Report.Error?.Message, comparisonType: StringComparison.Ordinal);
            string message = Assert.Single(messages);
            Assert.Contains(Path.GetFileName(fileName), message, comparisonType: StringComparison.Ordinal);
            Assert.Contains("version 11", message, comparisonType: StringComparison.Ordinal);
        }
        finally
        {
            manager?.Dispose();
            FileBoundary.Log = previousLog;
            LegacyApplication.MessageHandler = previousMessage;
            if (File.Exists(fileName))
            {
                File.Delete(fileName);
            }
        }
    }

    [Fact]
    public void AnOldScenarioSetIsNamedWhenTheListIsRead()
    {
        string fileName = Path.Combine(EngineFixture.Root, "old.ohss");
        File.WriteAllText(fileName, contents: """{"$format":"OpenAoW","$version":11}""");
        Action<string> previousMessage = LegacyApplication.MessageHandler;
        List<string> messages = [];
        try
        {
            LegacyApplication.MessageHandler = messages.Add;
            _ = EngineFixture.Engine.GetHexSpriteSetFiles("*.ohss");
            string message = Assert.Single(messages);
            Assert.Contains("old.ohss", message, comparisonType: StringComparison.Ordinal);
            Assert.Contains("version 11", message, comparisonType: StringComparison.Ordinal);
        }
        finally
        {
            LegacyApplication.MessageHandler = previousMessage;
            if (File.Exists(fileName))
            {
                File.Delete(fileName);
            }
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ANarrowUserLibraryIsRecordedAndNamed(bool heroes)
    {
        EnginePersistableFactory factory = new(EngineFixture.Engine);
        JsonObject root;
        if (heroes)
        {
            using HeroLibrary source = new(null) { Holder = EngineFixture.Engine, LibraryName = "narrow" };
            _ = new Hero(source) { Holder = EngineFixture.Engine };
            ObjectNode tree = TreeWriter.Write(source, factory);
            root = DocumentBackend.Write(tree, classValue: FormatSchema.Current.Get("HeroLibrary"), schema: FormatSchema.Current, engine: "game");
        }
        else
        {
            using ItemLibrary source = new(null) { Holder = EngineFixture.Engine, Name = "narrow" };
            _ = new Item(source) { Holder = EngineFixture.Engine };
            ObjectNode tree = TreeWriter.Write(source, factory);
            root = DocumentBackend.Write(tree, classValue: FormatSchema.Current.Get("ItemLibrary"), schema: FormatSchema.Current, engine: "game");
        }

        string memberName = heroes ? "Player" : "ItemType";
        JsonObject item = (JsonObject)((JsonArray)root[heroes ? "Heroes" : "Items"]!).Items[0];
        if (item.Find(memberName) is { } member)
        {
            member.Value = new JsonInteger(300);
        }
        else
        {
            _ = item.Add(memberName, new JsonInteger(300));
        }

        JsonObject document = new JsonObject()
            .Add("$format", new JsonString(OwnFormat.FormatName))
            .Add("$version", new JsonInteger(OwnFormat.CurrentVersion))
            .Add("$kind", new JsonString(heroes ? "hero-list" : "item-list"))
            .Add("$container", new JsonObject().Add("profile", new JsonString(heroes ? "hero-list" : "item-list")).Add("compression", new JsonString("none")))
            .Add("root", root);
        string fileName = Path.Combine(EngineFixture.Root, "User", heroes ? "narrow.oahl" : "narrow.oail");
        _ = Directory.CreateDirectory(Path.GetDirectoryName(fileName)!);
        File.WriteAllBytes(fileName, bytes: GameFiles.Write(document));
        Action<FileLogRecord>? previousLog = FileBoundary.Log;
        Action<string> previousMessage = LegacyApplication.MessageHandler;
        List<FileLogRecord> records = [];
        List<string> messages = [];
        EngineObject? manager = null;
        try
        {
            FileBoundary.Log = records.Add;
            LegacyApplication.MessageHandler = messages.Add;
            if (heroes)
            {
                HeroLibraryManager heroManager = new(null) { Holder = EngineFixture.Engine };
                manager = heroManager;
                heroManager.ReadUserLibraries();
                Assert.Equal(1, heroManager.GetCount());
            }
            else
            {
                ItemLibraryManager itemManager = new(null) { Holder = EngineFixture.Engine };
                manager = itemManager;
                itemManager.ReadUserLibraries();
                Assert.Equal(1, itemManager.Libraries.Count);
            }

            string message = Assert.Single(messages);
            Assert.Contains(Path.GetFileName(fileName), message, comparisonType: StringComparison.Ordinal);
            Assert.Contains(memberName, message, comparisonType: StringComparison.Ordinal);
            Assert.Contains("300", message, comparisonType: StringComparison.Ordinal);
            Assert.Contains(records, record => record.Report.Error?.Path?.Contains(memberName, comparisonType: StringComparison.Ordinal) == true && record.Report.Error.Value == "300");
        }
        finally
        {
            manager?.Dispose();
            FileBoundary.Log = previousLog;
            LegacyApplication.MessageHandler = previousMessage;
            if (File.Exists(fileName))
            {
                File.Delete(fileName);
            }
        }
    }

    [Fact]
    public void APartlyLoadedHeroListIsNotWrittenOverItsOldFile()
    {
        EnginePersistableFactory factory = new(EngineFixture.Engine);
        using HeroLibrary source = new(null) { Holder = EngineFixture.Engine, LibraryName = "partial" };
        _ = new Hero(source) { Holder = EngineFixture.Engine };
        ObjectNode tree = TreeWriter.Write(source, factory);
        JsonObject root = DocumentBackend.Write(tree, classValue: FormatSchema.Current.Get("HeroLibrary"), schema: FormatSchema.Current, engine: "game");
        JsonObject document = new JsonObject()
            .Add("$format", new JsonString(OwnFormat.FormatName))
            .Add("$version", new JsonInteger(OwnFormat.CurrentVersion))
            .Add("$kind", new JsonString("hero-list"))
            .Add("$container", new JsonObject().Add("profile", new JsonString("hero-list")).Add("compression", new JsonString("none")))
            .Add("root", root);
        string fileName = Path.Combine(EngineFixture.Root, "User", "x.ahl");
        _ = Directory.CreateDirectory(Path.GetDirectoryName(fileName)!);
        File.WriteAllBytes(fileName, bytes: GameFiles.Write(document));
        byte[] oldBytes = File.ReadAllBytes(fileName);
        EngineClass heroClass = EngineClass.Of<Hero>();
        Action<string> previousMessage = LegacyApplication.MessageHandler;
        List<string> messages = [];
        try
        {
            LegacyApplication.MessageHandler = messages.Add;
            EngineFixture.Engine.UnregisterEngineClasses([heroClass]);
            using HeroLibraryManager manager = new(null) { Holder = EngineFixture.Engine };
            manager.ReadUserLibraries();
            manager.WriteUserLibraries();
            Assert.Equal(oldBytes, File.ReadAllBytes(fileName));
            Assert.False(File.Exists(Path.Combine(EngineFixture.Root, "User", "partial.oahl")));
            Assert.Contains(messages, message => message.Contains("not be written", comparisonType: StringComparison.Ordinal)
                || message.Contains("not written", comparisonType: StringComparison.Ordinal));
        }
        finally
        {
            EngineFixture.Engine.RegisterEngineClasses([heroClass]);
            LegacyApplication.MessageHandler = previousMessage;
            if (File.Exists(fileName))
            {
                File.Delete(fileName);
            }
        }
    }
}
