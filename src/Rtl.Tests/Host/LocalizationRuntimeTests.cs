using Aow.Platform;
using Aow.Rtl.Localize;

namespace Aow.Rtl.Tests;

public sealed class LocalizationRuntimeTests
{
    [Fact]
    public void DictionaryOpensFromTheStartupDirectoryAfterTheCurrentDirectoryChangesOnEveryPlatform()
    {
        using ProbeDirectory probe = new();
        string gameRoot = Path.Combine(probe.Root, "game");
        string userRoot = Path.Combine(probe.Root, "user");
        _ = Directory.CreateDirectory(Path.Combine(gameRoot, "Dict"));
        _ = Directory.CreateDirectory(Path.Combine(gameRoot, "Scenario", "Custom"));
        _ = Directory.CreateDirectory(userRoot);
        File.WriteAllBytes(Path.Combine(gameRoot, "Dict", "ResStr.mld"), bytes: EmptyDictionary());
        File.WriteAllBytes(Path.Combine(gameRoot, "Dict", "AoW.mld"), bytes: EmptyDictionary());
        LayeredFileSystem files = new(gameRoot, userDirectory: userRoot);
        IFileSystem savedFiles = RtlHost.Files;
        string savedStartup = LocalizationRuntime.StartupDirectory;
        try
        {
            RtlHost.Files = files;
            LocalizationRuntime.ClearDictionaries();
            LocalizationRuntime.StartupDirectory = "";
            IvBinaryDictionary resource = new() { FileName = $@"{files.VirtualDrive}\Dict\ResStr.mld" };
            resource.NameDictionary("ResourceStringDictionary");
            resource.Open();
            string expectedStartup = OperatingSystem.IsWindows() ? gameRoot : $@"{files.VirtualDrive}\";
            Assert.Equal(expectedStartup, LocalizationRuntime.StartupDirectory);
            Assert.True(files.SetCurrentDirectory(@"Scenario\Custom"));
            Assert.True(LocalizationRuntime.Dictionary("AoW").IsOpen);
        }
        finally
        {
            LocalizationRuntime.ClearDictionaries();
            LocalizationRuntime.StartupDirectory = savedStartup;
            RtlHost.Files = savedFiles;
        }
    }

    [Fact]
    public void PhysicalDictionaryOpensFromTheStartupDirectoryAfterTheCurrentDirectoryChangesOnEveryPlatform()
    {
        using ProbeDirectory probe = new();
        string gameRoot = Path.Combine(probe.Root, "game");
        _ = Directory.CreateDirectory(Path.Combine(gameRoot, "Dict"));
        _ = Directory.CreateDirectory(Path.Combine(gameRoot, "Scenario", "Custom"));
        File.WriteAllBytes(Path.Combine(gameRoot, "Dict", "ResStr.mld"), bytes: EmptyDictionary());
        File.WriteAllBytes(Path.Combine(gameRoot, "Dict", "AoW.mld"), bytes: EmptyDictionary());
        PhysicalFileSystem files = new();
        IFileSystem savedFiles = RtlHost.Files;
        string savedStartup = LocalizationRuntime.StartupDirectory;
        try
        {
            RtlHost.Files = files;
            Assert.True(files.SetCurrentDirectory(gameRoot));
            LocalizationRuntime.ClearDictionaries();
            LocalizationRuntime.StartupDirectory = "";
            IvBinaryDictionary resource = new() { FileName = Path.Combine(gameRoot, "Dict", "ResStr.mld") };
            resource.NameDictionary("ResourceStringDictionary");
            resource.Open();
            Assert.Equal(gameRoot, LocalizationRuntime.StartupDirectory);
            Assert.True(files.SetCurrentDirectory(Path.Combine(gameRoot, "Scenario", "Custom")));
            Assert.True(LocalizationRuntime.Dictionary("AoW").IsOpen);
        }
        finally
        {
            LocalizationRuntime.ClearDictionaries();
            LocalizationRuntime.StartupDirectory = savedStartup;
            RtlHost.Files = savedFiles;
        }
    }

    private static byte[] EmptyDictionary()
    {
        using MemoryStream stream = new();
        using BinaryWriter writer = new(stream);
        byte[] header = new byte[42];
        "MLD\x03"u8.CopyTo(header);
        header[4] = header[5] = header[6] = 1;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(12), value: 3);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(14), value: 42);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(18), value: 0);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(20), value: 120);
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

        return stream.ToArray();
    }
}
