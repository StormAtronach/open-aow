using System.Collections;
using System.Reflection;
using System.Runtime.ExceptionServices;

using System.Text.Json;
using Aow.Engine;
using Aow.Engine.Nodes;

using Aow.Game.Draw;
using Aow.Game.Draw.Images;

using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Rtl.Localize;

namespace Aow.Game.Tests;

internal static class OrderingRecording
{
    internal static void Check(string name, SortedDictionary<string, string> actual)
    {
        Assert.Equal(ConstructionSnapshot.Keys(name), actual.Keys);
        foreach (KeyValuePair<string, string> pair in actual)
        {
            ConstructionSnapshot.Check(name, pair.Key, actual: pair.Value);
        }
    }

    internal static EngineObject Direct(Type type, CustomNode? owner)
    {
        try
        {
            return EngineClassCreation.OwnerConstructor(type) is { } ctor
                ? (EngineObject)ctor.Invoke(EngineClassCreation.OwnerArguments(ctor, owner))
                : type.GetMethod("Create", bindingAttr: BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly, types: [typeof(CustomNode)]) is { } factory
                ? (EngineObject)factory.Invoke(null, parameters: [owner])!
                : throw new InvalidOperationException($"{type.FullName} has no public construction entry.");
        }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            throw;
        }
    }

    internal static EngineObject Create(Type type, CustomNode? owner, int route, GameEngine engine) => route switch
    {
        0 => Direct(type, owner),
        1 => EngineClass.Of(type).CreateInstance(owner, holder: EngineFixture.Engine),
        2 => EngineClass.Of(type).CreateInstance(owner, holder: EngineFixture.Engine),
        _ => engine.CreateEngineObject(EngineClass.Of(type).ClassId, owner)
    };

    internal sealed class Fixture : IDisposable
    {
        private readonly int _seed = EngineFixture.Engine.Random.Seed;

        internal IvBinaryDictionary Dictionary { get; } = EngineFixture.Engine.Dictionary;

        private readonly IDisposable _setScope = EngineFixture.UsePack(EngineFixture.Engine.GamePackOrNull);
        private readonly IDisposable _mapScope = EngineFixture.UseMap(EngineFixture.Engine.StrategicMapOrNull);

        internal ImageLibraryManager Manager { get; } = new ImageLibraryManager(null);
        internal GameEngine Engine { get; }

        internal Fixture(Type? type = null)
        {
            EngineFixture.Engine.Random.Seed = 123456789;
            GamePack value = EngineFixture.CreateGamePack(Manager);
            if (type == typeof(ArmyHexSprite))
            {
                value.UnitGraphicsResources = new UnitGFXResourceList(null) { Holder = EngineFixture.Engine };
            }

            EngineFixture.SetPack(value);
            EngineFixture.SetMap(null);
            if (type != typeof(ArmyHexSprite))
            {
                // The pack holds no unit graphics here, as before the game data loads.
                EngineFixture.Engine.GamePack.UnitGraphicsResources = null!;
            }

            EngineFixture.Engine.Random.Seed = 123456789;
            // A bare engine has no settings and no dictionary. The nodes it creates read the fixture's.
            // The bare engine stands for the engine the object is built for. A new ability or spell reads that
            // engine's pack (issue 335), so the engine holds the fixture's pack.
            Engine = new GameEngine(null) { Registry = EngineFixture.Engine.Registry, Dictionary = EngineFixture.Engine.Dictionary, GamePack = EngineFixture.Engine.GamePack };
            Engine.Random.Seed = 123_456_789;
            Engine.Options &= ~GameEngine.VerifyClasses;
            // A node this engine creates reads the pack of this engine, which is the fixture's pack (issue 335).
            Engine.GamePack = value;
            foreach (EngineClass? descriptor in EngineClass.All.Where(x => x.Type == type))
            {
                try
                {
                    Engine.UnregisterEngineClasses([Engine.GetEngineClass(descriptor.ClassId)]);
                }
                catch (Exception error) when (PortedExceptions.Is(error)) { }
                Engine.RegisterEngineClasses([descriptor]);
            }
        }

        public void Dispose()
        {
            Engine.Dispose();
            EngineFixture.Engine.Dictionary = Dictionary;
            // The constructor sets null for every type but the army sprite.
            EngineFixture.Engine.GamePackOrNull?.UnitGraphicsResources?.Dispose();
            _setScope.Dispose();
            _mapScope.Dispose();
            EngineFixture.Engine.Random.Seed = _seed;
            Manager.Dispose();
        }
    }

    internal static string Snapshot(object value)
    {
        Dictionary<object, string> visited = [with(ReferenceEqualityComparer.Instance)];
        object? State(object? item, string path, Type? declaredType = null)
        {
            if (OriginalValueSnapshot.TryRender(item, declaredType: declaredType, rendered: out object? originalValue))
            {
                return originalValue;
            }

            if (item is null)
            {
                return null;
            }

            Type type = item.GetType();
            if (item is string text)
            {
                return text;
            }

            if (type.IsEnum)
            {
                return Convert.ToInt64(item);
            }

            if (type.IsPrimitive || item is string || item is decimal)
            {
                return item;
            }

            if (item is Type represented)
            {
                return represented.FullName;
            }

            if (item is Delegate handler)
            {
                return HandlerNames.Of(handler);
            }

            if (!type.IsValueType)
            {
                if (visited.TryGetValue(item, out string? found))
                {
                    return $"$ref:{found}";
                }

                visited.Add(item, path);
            }
            if (item is Array array)
            {
                return array.Cast<object?>().Select((x, i) => State(x, path: $"{path}[{i}]", declaredType: type.GetElementType())).ToArray();
            }

            if (InlineArrays.Elements(item) is { } elements)
            {
                return elements.Select((x, i) => State(x, path: $"{path}[{i}]", declaredType: InlineArrays.ElementType(item))).ToArray();
            }

            if (item is IList list)
            {
                return list.Cast<object?>().Select((x, i) => State(x, path: $"{path}[{i}]", declaredType: type.IsGenericType ? type.GetGenericArguments()[0] : null)).ToArray();
            }

            SortedDictionary<string, object?> fields = new(StringComparer.Ordinal) { ["$type"] = type.FullName };
            for (Type? current = type; current is not null && current != typeof(object) && current != typeof(object); current = current.BaseType)
            {
                foreach (FieldInfo field in current.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).OrderBy(MemberNames.Of, comparer: StringComparer.Ordinal))
                {
                    if (MemberNames.Of(field) is "_engineClass" or "EngineClass" or "Holder" or "Creator" or "_slotEngine" or "ConstructionHolder" or "_rememberedEngine" or "GameEngine" or "Aow.Rtl.IAddressed.Address")
                    {
                        continue; // the descriptor cache and the link to the engine are not constructor state
                    }

                    string key = $"{current.Name}.{MemberNames.Of(field)}";
                    object? child = field.GetValue(item);
                    if (MemberNames.Of(field) is "_owner" or "Owner")
                    {
                        fields[key] = child is null ? null : "$owner";
                        continue;
                    }
                    fields[key] = State(child, path: $"{path}.{key}", declaredType: field.FieldType);
                }
            }

            return fields;
        }
        return JsonSerializer.Serialize(State(value, path: "$"));
    }
}
