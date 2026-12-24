using Aow.Engine.Nodes;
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
            Assert.Equal(fileName, record.Path);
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
}
