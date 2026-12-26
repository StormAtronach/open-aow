using System.Collections;
using System.Reflection;
using System.Runtime.ExceptionServices;

using System.Text.Json;
using Aow.Engine;
using Aow.Engine.Nodes;

using Aow.Game.Draw.Images;

using Aow.Game.Magic.Spells;
using Aow.Game.World;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

[Collection("Engine")]
[EngineState]
public sealed class RemainingConstructionTests
{
    private sealed class RemainingOwner : EngineFixture.Owner
    {

        internal List<string> Observations { get; } = [];

        public override int AddChild(EngineObject? child)
        {
            _ = base.AddChild(child);
            Observations.Add(Snapshot(child!)); // No test adds null.
            return Members.Count - 1;
        }

        public override int RemoveChild(EngineObject? child) => base.RemoveChild(child) < 0 ? -1 : 0;
    }

    private sealed class Fixture : IDisposable
    {
        private readonly IDisposable _previousSetScope = EngineFixture.UsePack(EngineFixture.Engine.GamePackOrNull);
        private readonly IDisposable _previousMapScope = EngineFixture.UseMap(EngineFixture.Engine.StrategicMapOrNull);
        private readonly ImageLibraryManager _manager = new(null);
        private readonly MapObjectResourceList _combatResources = new(null) { Holder = EngineFixture.Engine };

        internal Fixture()
        {
            GamePack set = EngineFixture.Configure(EngineFixture.CreateGamePack(_manager), value => { value.CombatResources = _combatResources; });
            EngineFixture.SetPack(set);
            EngineFixture.SetMap(null);
            // The pack holds no unit graphics here, as before the game data loads.
            EngineFixture.Engine.GamePack.UnitGraphicsResources = null!;
            EngineFixture.Engine.Random.Seed = 123456789;
        }

        public void Dispose()
        {
            _previousSetScope.Dispose();
            _previousMapScope.Dispose();
            _combatResources.Dispose();
            _manager.Dispose();
        }
    }

    private static string Snapshot(object value)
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

            if (item is GameEngine)
            {
                return "$engine";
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
                    if (MemberNames.Of(field) is "_engineClass" or "EngineClass" or "_actionClass" or "ActionClass" or "_groupClass" or "GroupClass" or "Holder" or "_rememberedEngine" or "GameEngine" or "Aow.Rtl.IAddressed.Address" or "Creator")
                    {
                        continue; // the descriptor caches and the link to the engine are not constructor state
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

    private static readonly string[] s_names =
    [
        "Aow.Game.AI.Groups.AIGroupRazeControl",
        "Aow.Game.AI.Groups.AIGroupDefendTargetSelector",
        "Aow.Game.AI.Groups.AIGroupWanderControl",
        "Aow.Game.UI.Controls.Alignment",
        "Aow.Game.UI.Controls.DirtyRectangle",
        "Aow.Game.Draw.Point3D",
        "Aow.Game.Draw.Point3DList",
        "Aow.Game.UI.Windows.HtmlMemo+ChangeInfo",
        "Aow.Game.UI.Controls.ColorChange",
        "Aow.Game.Session.SetupPackage",
        "Aow.Game.Session.RemotePlayer",
        "Aow.Game.Session.RemotePlayerList",
        "Aow.Game.Session.PlayerSetupSettings",
        "Aow.Game.Session.SetupSettings",
        "Aow.Game.Session.CustomizeLeaderControl",
        "Aow.Game.Combat.CombatAbilityRef",
        "Aow.Game.Combat.RangedObstacle",
        "Aow.Game.Combat.BattleAIMove",
        "Aow.Game.Combat.BattleAI",
        "Aow.Game.Combat.UnitPositionControl",
        "Aow.Game.Combat.CombatMoveControlSettings",
        "Aow.Game.Combat.TacticalBattleUnit",
        "Aow.Game.Combat.TacticalBattlePlayer",
        "Aow.Game.Combat.TacticalBattlePlayerList",
        "Aow.Game.Combat.TacticalBattle",
        "Aow.Game.Combat.RandomBattleMapGenerator",
        "Aow.Game.UI.Dialogs.CampaignScenarioPage",
        "Aow.Game.UI.Dialogs.WMCampaignScenarioPageList",
        "Aow.Game.Session.WorldMapCampaignScenario",
        "Aow.Game.Session.WorldMapCampaign",
        "Aow.Game.UI.Controls.FileTime",
        "Aow.Game.AI.Groups.BehaviorAIGroup",
        "Aow.Game.AI.Groups.BehaviorAIGroupControl",
        "Aow.Game.AI.Groups.SkirmishAIGroup",
        "Aow.Game.AI.Groups.SkirmishAIGroupControl",
        "Aow.Game.AI.Groups.NormalAIGroup",
        "Aow.Game.AI.Groups.NormalAIGroupControl",
        "Aow.Game.AI.Groups.DefenderAIGroup",
        "Aow.Game.AI.Groups.DefenderAIGroupControl",
        "Aow.Game.AI.Groups.AggressorAIGroup",
        "Aow.Game.AI.Groups.AggressorAIGroupControl",
        "Aow.Game.AI.Groups.ExpanderAIGroup",
        "Aow.Game.AI.Groups.ExpanderAIGroupControl",
        "Aow.Game.AI.Groups.ScorcherAIGroup",
        "Aow.Game.AI.Groups.ScorcherAIGroupControl",
        "Aow.Game.World.Structures.CityProductionControl",
        "Aow.Game.Units.MigrationItem",
        "Aow.Game.World.Structures.MigrationList",
        "Aow.Game.World.Structures.CityEnchantment",
        "Aow.Game.AI.AICityUpgradeBudget",
        "Aow.Game.AI.AICityResearchBudget",
        "Aow.Game.AI.AICityFortifyBudget",
        "Aow.Game.AI.CityAIPlayerAction",
        "Aow.Game.Units.PrisonersArmy",
        "Aow.Game.Events.ExecuteEventLogCallbackList",
        "Aow.Game.Events.EventLogList",
        "Aow.Game.Events.EventLogbook",
        "Aow.Game.World.Structures.DefendersArmy",
        "Aow.Game.AI.Groups.GuardAIGroup",
        "Aow.Game.AI.Groups.GuardAIGroupControl",
        "Aow.Game.AI.Groups.GuardAreaAIGroup",
        "Aow.Game.AI.Groups.GuardAreaAIGroupControl",
        "Aow.Game.AI.Groups.PatrolAIGroup",
        "Aow.Game.AI.Groups.PatrolAIGroupControl",
        "Aow.Game.AI.Groups.RefugeAIGroup",
        "Aow.Game.AI.Groups.RefugeAIGroupControl",
        "Aow.Game.AI.Groups.RaidAIGroup",
        "Aow.Game.AI.Groups.RaidAIGroupControl",
        "Aow.Game.AI.Groups.ScoutAIGroup",
        "Aow.Game.AI.Groups.ScoutAIGroupControl",
        "Aow.Game.Units.ExplorationSiteItemList",
        "Aow.Game.AI.Groups.PassiveAIGroup",
        "Aow.Game.AI.Groups.PassiveAIGroupControl",
        "Aow.Game.AI.Groups.FortifyAIGroup",
        "Aow.Game.AI.Groups.FortifyAIGroupControl",
        "Aow.Game.AI.Groups.SuicidalAIGroup",
        "Aow.Game.AI.Groups.SuicidalAIGroupControl",
        "Aow.Game.AI.Groups.TransportAIGroup",
        "Aow.Game.AI.Groups.TransportAIGroupControl",
        "Aow.Game.UI.Grids.PageTurnControl",
        "Aow.Game.World.Structures.ProductionPlaceControl",
        "Aow.Game.World.Structures.ShipyardConstructionControl",
        "Aow.Game.Magic.Spells.SmokeCloudEnchantment",
        "Aow.Game.Magic.Spells.FireStormSpell",
        "Aow.Game.Magic.Spells.DivineStormSpell",
        "Aow.Game.Magic.Spells.DeathStormSpell",
        "Aow.Game.Magic.Spells.IceStormSpell",
        "Aow.Game.Magic.Spells.LightningStormSpell",
        "Aow.Game.Magic.Spells.PestilenceStormSpell",
        "Aow.Game.World.Structures.TowerConstructionControl",
    ];

    public static IEnumerable<object[]> Classes => s_names.Select(name => new object[] { name });
    public static IEnumerable<object[]> GuardedClasses => s_names.Where(name => name.StartsWith("Aow.Game.Magic.Spells.", comparisonType: StringComparison.Ordinal) && name.EndsWith("StormSpell", comparisonType: StringComparison.Ordinal)).Select(name => new object[] { name });

    private static object? Invoke(Func<object?> action)
    {
        try
        {
            return action();
        }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            throw;
        }
    }

    private static object Create(Type type, CustomNode owner, int route)
    {
        if (route == 1)
        {
            return EngineClass.Of(type).CreateInstance(owner, holder: EngineFixture.Engine);
        }

        if (route == 2)
        {
            // The bare engine stands for the engine the object is built for. A new ability or spell reads that
            // engine's pack (issue 335), so the engine holds the fixture's pack.
            using GameEngine engine = new(null!) { GamePack = EngineFixture.Engine.GamePack };
            EngineClass meta = EngineClass.Of(type);
            engine.Options &= ~GameEngine.VerifyClasses;
            try
            {
                engine.UnregisterEngineClasses([engine.GetEngineClass(meta.ClassId)]);
            }
            catch (Exception error) when (PortedExceptions.Is(error)) { }
            engine.RegisterEngineClasses([EngineClass.Of(type)]);
            return engine.CreateEngineObject(meta.ClassId, owner);
        }
        if (route == 3)
        {
            EngineClass meta = EngineClass.Of(type);
            return Invoke(() => meta.GetType().GetMethod("CreateInstance", types: [typeof(CustomNode), typeof(EngineObject)])!.Invoke(meta, parameters: [owner, EngineFixture.Engine]))!;
        }
        MethodInfo? factory = type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly).SingleOrDefault(x => x.Name == "Create");
        bool node = typeof(EngineObject).IsAssignableFrom(type);
        // A helper that is no engine node takes the node that creates it (issue 224). The fixture engine
        // creates it here, so its pack reads reach the fixture's pack (issue 335).
        ConstructorInfo? constructor = node ? EngineClassCreation.OwnerConstructor(type) : type.GetConstructor([]) ?? type.GetConstructor([typeof(EngineObject)]);
        return factory is not null
            ? Invoke(() => factory.Invoke(null, parameters: factory.GetParameters().Length == 0 ? [] : [owner]))!
            : constructor is not null
            ? Invoke(() => constructor.Invoke(node
                ? EngineClassCreation.OwnerArguments(constructor, owner)
                : [.. constructor.GetParameters().Select(x => x.ParameterType == typeof(EngineObject) ? EngineFixture.Engine : null)]))!
            : throw new InvalidOperationException($"{type.FullName} has no declared completed construction signature.");
    }

    private static void Check(string name, string key, string actual) => ConstructionSnapshot.Check("RemainingConstruction", key: $"{name}.{key}", actual);

    [Theory]
    [MemberData(nameof(Classes))]
    public void ConstructorStateAndCreationRoutesMatchTheBaseCommit(string name)
    {
        Type type = typeof(Spell).Assembly.GetType(name)!;
        bool engineObject = typeof(EngineObject).IsAssignableFrom(type);
        for (int ownerMode = 0; ownerMode < (engineObject ? 2 : 1); ownerMode++)
        {
            for (int route = 0; route < (engineObject ? 4 : 1); route++)
            {
                using Fixture fixture = new();
                RemainingOwner? owner = ownerMode == 0 ? null : new RemainingOwner();
                object? value = null;
                string state;
                List<string> states = [];
                try
                {
                    value = Create(type, owner!, route);
                    Assert.IsType(type, @object: value);
                    if (engineObject)
                    {
                        Assert.Same(owner, ((EngineObject)value).Owner);
                    }

                    state = $"success:{Snapshot(value)}";
                }
                catch (Exception error)
                {
                    state = $"failure:{error.GetType().FullName}:{error.Message}";
                }
                finally
                {
                    try
                    {
                        (value as IDisposable)?.Dispose();
                    }
                    catch (Exception error)
                    {
                        states.Add($"destroy:{error.GetType().FullName}:{error.Message}");
                    }
                }
                states.Add(state);
                states.Add($"owner:{owner?.Members.Count ?? 0}");
                if (owner is not null)
                {
                    states.Add(JsonSerializer.Serialize(owner.Observations));
                }

                Check(name, key: $"owner{ownerMode}route{route}", actual: string.Join("\n", values: states));
                Assert.StartsWith("success:", state);
            }
        }
    }

    [Theory]
    [MemberData(nameof(GuardedClasses))]
    public void PlainStormConstructorsKeepOwnerAndSpellState(string name)
    {
        Type type = typeof(Spell).Assembly.GetType(name)!;
        for (int route = 0; route < 4; route++)
        {
            using Fixture fixture = new();
            RemainingOwner owner = new();
            Spell value = Assert.IsAssignableFrom<Spell>(Create(type, owner, route));
            Assert.IsType(type, @object: value);
            Assert.Same(owner, value.Owner);
            Assert.Same(value, Assert.Single(owner.Members));
            Assert.NotNull(value.SpellText);
            Assert.NotNull(value.CastImages);
            value.Dispose();
            Assert.Empty(owner.Members);
            Assert.Equal(1, owner.Removals);
        }
    }
}
