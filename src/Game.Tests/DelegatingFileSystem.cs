using System.Reflection;
using Aow.Platform;

namespace Aow.Game.Tests;

// A wrapper forwards every member. The interface defaults read host paths, and a store
// such as the layered file system keeps Delphi paths. A member left to the default
// answers the host instead of the inner store.
internal class DelegatingFileSystem(IFileSystem inner) : IFileSystem
{
    protected IFileSystem Inner { get; } = inner;

    public string CurrentDirectory => Inner.CurrentDirectory;

    public string VirtualDrive => Inner.VirtualDrive;

    public string ExtractRelativePath(string baseFile, string destination) => Inner.ExtractRelativePath(baseFile, destination: destination);

    public bool SetCurrentDirectory(string path) => Inner.SetCurrentDirectory(path);

    public string ExpandPath(string path) => Inner.ExpandPath(path);

    public virtual Stream Open(string path, FileOpenMode mode) => Inner.Open(path, mode: mode);

    public bool FileExists(string path) => Inner.FileExists(path);

    public bool DirectoryExists(string path) => Inner.DirectoryExists(path);

    public virtual bool DeleteFile(string path) => Inner.DeleteFile(path);

    public virtual bool RenameFile(string source, string target) => Inner.RenameFile(source, target: target);

    public virtual bool ReplaceFile(string source, string target) => Inner.ReplaceFile(source, target: target);

    public bool IsExternalPath(string path) => Inner.IsExternalPath(path);
    public string Layer(string path) => Inner.Layer(path);

    public string? UserDirectory => Inner.UserDirectory;

    public string HostPath(string path) => Inner.HostPath(path);

    public bool IsExternalPath(string path) => Inner.IsExternalPath(path);

    public string? UserFolder(string path) => Inner.UserFolder(path);

    public bool CreateDirectory(string path) => Inner.CreateDirectory(path);

    public bool RemoveDirectory(string path) => Inner.RemoveDirectory(path);

    public int GetAttributes(string path) => Inner.GetAttributes(path);

    public int SetAttributes(string path, int attributes) => Inner.SetAttributes(path, attributes: attributes);

    public DateTime? LastWriteTime(string path) => Inner.LastWriteTime(path);

    public IEnumerable<RtlFileEntry> Enumerate(string directory) => Inner.Enumerate(directory);
}

public sealed class DelegatingFileSystemTests
{
    [Fact]
    public void ForwardedDriveAndRelativePathMatchTheInnerStore()
    {
        string root = Path.Combine(Path.GetTempPath(), $"open-aow-drive-{Guid.NewGuid():N}");
        _ = Directory.CreateDirectory(root);
        try
        {
            LayeredFileSystem inner = new(root, userDirectory: root);
            DelegatingFileSystem wrapper = new(inner);
            Assert.Equal(inner.VirtualDrive, wrapper.VirtualDrive);
            Assert.Equal(inner.ExtractRelativePath(@"a\b", destination: @"a\c"), wrapper.ExtractRelativePath(@"a\b", destination: @"a\c"));
        }
        finally
        {
            Directory.Delete(root);
        }
    }

    [Fact]
    public void DelegatingWrapperImplementsEveryFileMember()
    {
        List<string> leftToDefault = [];
        foreach (Assembly assembly in Assemblies())
        {
            foreach (Type type in assembly.GetTypes())
            {
                if (!IsDelegatingWrapper(type))
                {
                    continue;
                }

                InterfaceMapping map = type.GetInterfaceMap(typeof(IFileSystem));
                for (int i = 0; i < map.InterfaceMethods.Length; i++)
                {
                    MethodInfo implemented = map.TargetMethods[i];
                    if (implemented.DeclaringType == typeof(IFileSystem))
                    {
                        leftToDefault.Add($"{type.FullName}.{map.InterfaceMethods[i].Name}");
                    }
                }
            }
        }

        Assert.Equal("", actual: string.Join(separator: "\n", values: leftToDefault));
    }

    // The scan loads these assemblies and no others: this test assembly, Rtl, Platform,
    // Game (the engine sources compile into Game), Headless, and the desktop assembly Aow
    // by Assembly.Load. A wrapper in Graphics, Formats, Analyzers, Convert, AppIcon,
    // IconTool, Rtl.Tests, Formats.Tests, or any other assembly is outside this scan.
    // A wrapper is a non-abstract class that implements IFileSystem and stores an
    // IFileSystem in an instance field or an instance property on the class or on a base.
    // A delegate, a method, a local, and a static member stay outside the detection.
    private static List<Assembly> Assemblies()
    {
        return
        [
            typeof(DelegatingFileSystem).Assembly,
            typeof(IFileSystem).Assembly,
            typeof(LayeredFileSystem).Assembly,
            typeof(GameEngine).Assembly,
            typeof(Headless.HeadlessHost).Assembly,
            Assembly.Load(new AssemblyName("Aow")),
        ];
    }

    // A delegating wrapper holds an inner file system, on its own type or on a base.
    private static bool IsDelegatingWrapper(Type type)
    {
        if (!type.IsClass || type.IsAbstract || !typeof(IFileSystem).IsAssignableFrom(type))
        {
            return false;
        }

        for (Type? current = type; current is not null && current != typeof(object); current = current.BaseType)
        {
            foreach (FieldInfo field in current.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (typeof(IFileSystem).IsAssignableFrom(field.FieldType))
                {
                    return true;
                }
            }

            foreach (PropertyInfo property in current.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (typeof(IFileSystem).IsAssignableFrom(property.PropertyType))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
