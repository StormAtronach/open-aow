using System.Reflection;
using Aow.Formats.Tree;
using Aow.Rtl;

namespace Aow.Formats;

/// <summary>Resolves a schema enum name where no game object exists. The converter and the backends use it.</summary>
public interface IEnumCatalog
{
    bool TryGet(string typeName, out EnumTypeInfo type);
}

/// <summary>A catalog built from explicit types. Tests register the enums a fixture names.</summary>
internal sealed class DictionaryEnumCatalog : IEnumCatalog
{
    private readonly Dictionary<string, EnumTypeInfo> _types = [];

    public DictionaryEnumCatalog(params Type[] enums)
    {
        foreach (Type type in enums)
        {
            EnumTypeInfo info = EnumTypeInfo.Describe(type);
            if (!_types.TryAdd(info.Name, info))
            {
                throw new InvalidOperationException($"The enum {info.Name} is registered twice.");
            }
        }
    }

    public bool TryGet(string typeName, out EnumTypeInfo type) => _types.TryGetValue(typeName, out type!);
}

/// <summary>
/// The catalogs registered for the process. Formats does not reference the units assembly.
/// The units register one reflection catalog. A second registration of the same assembly is ignored.
/// Two catalogs that both name one enum fail at the lookup.
/// </summary>
public static class EnumCatalog
{
    private static readonly Lock s_gate = new();
    private static readonly List<IEnumCatalog> s_catalogs = [];
    // A list searched by reference. A set takes each assembly's identity hash on the game thread
    // (issue 417). An application registers a handful of assemblies.
    private static readonly List<Assembly> s_assemblies = [];

    public static void Register(IEnumCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        lock (s_gate)
        {
            s_catalogs.Add(catalog);
        }
    }

    public static void RegisterReflection(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        lock (s_gate)
        {
            if (s_assemblies.Exists(registered => ReferenceEquals(registered, assembly)))
            {
                return;
            }

            s_assemblies.Add(assembly);

            s_catalogs.Add(new ReflectionEnumCatalog(assembly));
        }
    }

    public static EnumTypeInfo? Find(string typeName)
    {
        lock (s_gate)
        {
            EnumTypeInfo? found = Lookup(typeName);
            if (found is not null)
            {
                return found;
            }

            string? resolved = NameTable.ResolveStored(typeName);
            return resolved is null || resolved == typeName ? null : Lookup(resolved);
        }
    }

    private static EnumTypeInfo? Lookup(string typeName)
    {
        EnumTypeInfo? found = null;
        foreach (IEnumCatalog catalog in s_catalogs)
        {
            if (!catalog.TryGet(typeName, out EnumTypeInfo? type))
            {
                continue;
            }

            if (found is not null)
            {
                throw new InvalidOperationException($"The enum {typeName} is registered twice.");
            }

            found = type;
        }
        return found;
    }

    public static EnumTypeInfo Require(string typeName, string? file, string path)
        => Find(typeName) ?? throw new ConversionException(new FormatDiagnostic(Codes.Type, Message: $"The enum {typeName} is not in the catalog.")
        { File = file, Path = path });
}

internal sealed class ReflectionEnumCatalog : IEnumCatalog
{
    private readonly Dictionary<string, List<EnumTypeInfo>> _types = [];

    public ReflectionEnumCatalog(Assembly assembly)
    {
        Type[] found;
        try
        {
            found = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException error)
        {
            found = [.. error.Types.Where(type => type is not null).Cast<Type>()];
        }
        foreach (Type? type in found)
        {
            if (type is null || !type.IsEnum || type.IsGenericType)
            {
                continue;
            }

            string stored = NameTable.Stored(type);
            if (!_types.TryGetValue(stored, out List<EnumTypeInfo>? list))
            {
                list = [];
                _types.Add(stored, list);
            }
            try
            {
                list.Add(EnumTypeInfo.Describe(type));
            }
            catch (Exception error)
            {
                throw new InvalidOperationException($"Failed to describe enum '{stored}' ({type.FullName ?? type.Name}) during catalog registration.", innerException: error);
            }
        }
    }

    public bool TryGet(string typeName, out EnumTypeInfo type)
    {
        if (!_types.TryGetValue(typeName, out List<EnumTypeInfo>? list))
        {
            type = null!;
            return false;
        }
        if (list.Count != 1)
        {
            throw new InvalidOperationException($"The enum {typeName} is declared {list.Count} times.");
        }

        type = list[0];
        return true;
    }
}
