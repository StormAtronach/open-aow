using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Aow.Engine.Nodes;

using Aow.Game.Combat;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;

using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Real startup over the isolated host used by EngineStartupTests.
public sealed partial class EngineFixture : IDisposable
{
    private readonly RecordingHost _host = new("fixture");
    private static RecordingHost s_services = null!;

    // The input the fixture engine asks. It records each call with the caster kind and ids, then
    // releases the caster the call handed it, as the local input does after a dialog opens.
    internal sealed class RecordingPlayerInput : IPlayerInput
    {
        internal List<string> SpellCalls { get; } = [];
        internal List<string> CombatCalls { get; } = [];

        internal void Clear()
        {
            SpellCalls.Clear();
            CombatCalls.Clear();
        }

        public void ChooseSpellTargets(SpellCaster caster)
        {
            SpellCalls.Add($"{caster.GetType().Name}:{caster.CasterSpellId}:{caster.CasterSourceId}:{caster.InputView.Name}");
            _ = caster.Release();
        }

        public void ChooseCombatSpellTarget(CombatSpellCaster caster)
        {
            CombatCalls.Add($"{caster.GetType().Name}:{caster.CombatCasterSpellId}:{caster.CombatCasterSourceId}");
            _ = caster.Release();
        }
    }

    internal static RecordingPlayerInput PlayerInput { get; } = new();

    internal static GameEngine Engine { get; private set; } = null!;
    internal static GamePack GamePack { get; private set; } = null!;
    internal static string Root => s_services.GameRoot;
    internal static StrategicMap? GlobalMap => StrategicMap.Current;
    internal static GamePack? GlobalPack => GamePack.Current;
    internal static CombatMap? GlobalCombatMap => CombatMap.Current;

    private sealed class RestoreScope(Action restore) : IDisposable
    {
        private Action? _restore = restore;

        public void Dispose()
        {
            _restore?.Invoke();
            _restore = null;
        }
    }

    internal static IDisposable UseMap(StrategicMap? map)
    {
        StrategicMap? previousGlobal = StrategicMap.Current;
        StrategicMap? previousSlot = Engine.StrategicMap;
        SetMap(map);
        return new RestoreScope(() =>
        {
            Engine.StrategicMap = previousSlot;
            StrategicMap.Current = previousGlobal;
        });
    }

    internal static IDisposable UsePack(GamePack? pack)
    {
        GamePack? previousGlobal = GamePack.Current;
        GamePack? previousSlot = Engine.GamePack;
        SetPack(pack);
        return new RestoreScope(() =>
        {
            Engine.GamePack = previousSlot;
            GamePack.Current = previousGlobal;
        });
    }

    internal static IDisposable UseCombatMap(CombatMap? map)
    {
        CombatMap? previousGlobal = CombatMap.Current;
        CombatMap? previousSlot = Engine.CombatMap;
        SetCombatMap(map);
        return new RestoreScope(() =>
        {
            Engine.CombatMap = previousSlot;
            CombatMap.Current = previousGlobal;
        });
    }

    internal static void SetMap(StrategicMap? map)
    {
        Engine.StrategicMap = map;
        StrategicMap.Current = map;
    }

    internal static void SetPack(GamePack? pack)
    {
        Engine.GamePack = pack;
        GamePack.Current = pack;
    }

    internal static void SetCombatMap(CombatMap? map)
    {
        Engine.CombatMap = map;
        CombatMap.Current = map;
    }

    private static readonly Dictionary<FieldInfo, object?> s_state = [];

    internal static void RestoreEngine()
    {
        foreach (KeyValuePair<FieldInfo, object?> pair in s_state)
        {
            pair.Key.SetValue(Engine, pair.Value);
        }

        SetPack(GamePack);
        SetMap(Engine.StrategicMap);
        SetCombatMap(Engine.CombatMap);
    }

    public EngineFixture()
    {
        RtlHost.InstallHost(_host);
        s_services = _host;
        Engine = GameEngine.Create(null, playerInput: PlayerInput);
        GamePack = GamePack.Current!; // The engine makes the pack.
        for (Type? type = Engine.GetType(); type is not null && type != typeof(object); type = type.BaseType)
        {
            foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (!field.IsInitOnly)
                {
                    s_state.Add(field, field.GetValue(Engine));
                }
            }
        }

        _host.RestoreServices();
    }

    internal static void InstallServices() => RtlHost.InstallHost(s_services);

    internal static IRtlHost Services => s_services;

    internal static GamePack CreateGamePack(ImageLibraryManager manager)
    {
        GamePack value = GamePack.Create(null!, holder: Engine);
        MemberNames.Field(typeof(GamePack), name: "ImageLibraryManager")!.SetValue(value, value: manager);
        return value;
    }

    // Observers override insertion around this one membership and removal implementation.
    internal class Owner : CustomNode
    {
        // A recording owner stands outside the engine's tree. Its members reach the fixture's
        // engine through it, as the nodes of a real owner reach theirs.
        internal Owner() : base(null) => Holder = Engine;

        internal List<EngineObject> Members { get; } = [];
        internal int Removals { get; private set; }

        public override EngineObject GetChild(int index) => throw AbstractErrorException.Create("Abstract Error");

        public override void SetChild(int index, EngineObject? child) => throw AbstractErrorException.Create("Abstract Error");

        public override int GetCount() => throw AbstractErrorException.Create("Abstract Error");

        public override int AddChild(EngineObject? child)
        {
            Members.Add(child!); // No test adds null.
            return Members.Count - 1;
        }

        public override int RemoveChild(EngineObject? child)
        {
            Removals++;
            int index = Members.IndexOf(child!); // No test removes null.
            _ = Members.Remove(child!);
            return index;
        }
    }

    // A field that records membership as Owner does, for a test that needs the field itself.
    internal class RecordingField() : MapField(null!)
    {
        internal List<EngineObject> Members { get; } = [];

        public override int AddChild(EngineObject? child)
        {
            Members.Add(child!); // No test adds null.
            return Members.Count - 1;
        }

        public override int RemoveChild(EngineObject? child)
        {
            int index = Members.IndexOf(child!); // No test removes null.
            _ = Members.Remove(child!);
            return index;
        }
    }

    // A class with a typed owner takes only that owner (issue 158): a sprite a map field, a field
    // a map level, a race the race list and a production item the queue. These stand in for a
    // recording owner there and pass each membership change on to it.
    internal interface IForwarder
    {
        Owner Recorder { get; }
    }

    internal sealed class FieldOwner(Owner recorder) : MapField(null!), IForwarder
    {
        public Owner Recorder => recorder;

        public override int AddChild(EngineObject? child) => recorder.AddChild(child);

        public override int RemoveChild(EngineObject? child) => recorder.RemoveChild(child);
    }

    internal sealed class LevelOwner(Owner recorder) : MapLevel(null!), IForwarder
    {
        public Owner Recorder => recorder;

        public override int AddChild(EngineObject? child) => recorder.AddChild(child);

        public override int RemoveChild(EngineObject? child) => recorder.RemoveChild(child);
    }

    internal sealed class RaceListOwner(Owner recorder) : RaceList(null!), IForwarder
    {
        public Owner Recorder => recorder;

        public override int AddChild(EngineObject? child) => recorder.AddChild(child);

        public override int RemoveChild(EngineObject? child) => recorder.RemoveChild(child);
    }

    internal sealed class QueueOwner(Owner recorder) : World.Structures.ProductionQueue(null!), IForwarder
    {
        public Owner Recorder => recorder;

        public override int AddChild(EngineObject? child) => recorder.AddChild(child);

        public override int RemoveChild(EngineObject? child) => recorder.RemoveChild(child);
    }

    internal sealed class ContainerOwner(Owner recorder) : MapContainer(null!), IForwarder
    {
        public Owner Recorder => recorder;

        public override int AddChild(EngineObject? child) => recorder.AddChild(child);

        public override int RemoveChild(EngineObject? child) => recorder.RemoveChild(child);
    }

    // Issue 158 part 3: a troop takes a unit list, an item an item list, and the children of a
    // reference list, an event log and a player take their list.
    internal sealed class UnitsOwner(Owner recorder) : Units.UnitList(null!), IForwarder
    {
        public Owner Recorder => recorder;

        public override int AddChild(EngineObject? child) => recorder.AddChild(child);

        public override int RemoveChild(EngineObject? child) => recorder.RemoveChild(child);
    }

    internal sealed class ItemsOwner(Owner recorder) : Units.ItemList(null!), IForwarder
    {
        public Owner Recorder => recorder;

        public override int AddChild(EngineObject? child) => recorder.AddChild(child);

        public override int RemoveChild(EngineObject? child) => recorder.RemoveChild(child);
    }

    internal sealed class RecruitmentGroupsOwner(Owner recorder) : AI.AIRecruitmentGroupList(null!), IForwarder
    {
        public Owner Recorder => recorder;

        public override int AddChild(EngineObject? child) => recorder.AddChild(child);

        public override int RemoveChild(EngineObject? child) => recorder.RemoveChild(child);
    }

    internal sealed class ControlTargetsOwner(Owner recorder) : AI.Groups.AIGroupControlTargetList(null!), IForwarder
    {
        public Owner Recorder => recorder;

        public override int AddChild(EngineObject? child) => recorder.AddChild(child);

        public override int RemoveChild(EngineObject? child) => recorder.RemoveChild(child);
    }

    internal sealed class ProductionLocationsOwner(Owner recorder) : AI.Groups.AIGroupProductionLocationList(null!), IForwarder
    {
        public Owner Recorder => recorder;

        public override int AddChild(EngineObject? child) => recorder.AddChild(child);

        public override int RemoveChild(EngineObject? child) => recorder.RemoveChild(child);
    }

    internal sealed class UnitProductionsOwner(Owner recorder) : AI.Groups.AIGroupUnitProductionList(null!), IForwarder
    {
        public Owner Recorder => recorder;

        public override int AddChild(EngineObject? child) => recorder.AddChild(child);

        public override int RemoveChild(EngineObject? child) => recorder.RemoveChild(child);
    }

    internal sealed class CombatActionsOwner(Owner recorder) : CombatActionList(null!), IForwarder
    {
        public Owner Recorder => recorder;

        public override int AddChild(EngineObject? child) => recorder.AddChild(child);

        public override int RemoveChild(EngineObject? child) => recorder.RemoveChild(child);
    }

    internal sealed class TokenEventsOwner(Owner recorder) : Net.TokenEventReferenceList(null!), IForwarder
    {
        public Owner Recorder => recorder;

        public override int AddChild(EngineObject? child) => recorder.AddChild(child);

        public override int RemoveChild(EngineObject? child) => recorder.RemoveChild(child);
    }

    internal sealed class DiplomaticActionsOwner(Owner recorder) : DiplomaticActionList(null!), IForwarder
    {
        public Owner Recorder => recorder;

        public override int AddChild(EngineObject? child) => recorder.AddChild(child);

        public override int RemoveChild(EngineObject? child) => recorder.RemoveChild(child);
    }

    internal sealed class MoveTargetsOwner(Owner recorder) : World.Movement.MoveTargetList(null!), IForwarder
    {
        public Owner Recorder => recorder;

        public override int AddChild(EngineObject? child) => recorder.AddChild(child);

        public override int RemoveChild(EngineObject? child) => recorder.RemoveChild(child);
    }

    internal sealed class EventLogsOwner(Owner recorder) : Events.EventLogList(null!), IForwarder
    {
        public Owner Recorder => recorder;

        public override int AddChild(EngineObject? child) => recorder.AddChild(child);

        public override int RemoveChild(EngineObject? child) => recorder.RemoveChild(child);
    }

    internal sealed class PlayersOwner(Owner recorder) : PlayerCollection(null!), IForwarder
    {
        public Owner Recorder => recorder;

        public override int AddChild(EngineObject? child) => recorder.AddChild(child);

        public override int RemoveChild(EngineObject? child) => recorder.RemoveChild(child);
    }

    // A map makes its selection and visibility lists in its constructor. They stay its own
    // children, and forwarding starts once the map is built.
    internal sealed class MapOwner : GameMap, IForwarder
    {
        [SuppressMessage("Style", "IDE0290", Justification = "AddChild at EngineFixture.cs:287 reads Recorder. GameMap builds its selection and visibility lists during the base constructor, and those lists stay on the map while Recorder is null.")]
        public MapOwner(Owner recorder) : base(null) => Recorder = recorder;

        public Owner Recorder { get; }

        public override int AddChild(EngineObject? child) => Recorder is null ? base.AddChild(child) : Recorder.AddChild(child);

        public override int RemoveChild(EngineObject? child) => Recorder is null ? base.RemoveChild(child) : Recorder.RemoveChild(child);
    }

    // The owner a construction test passes for the type: the recorder itself, or an owner of the
    // type's owner type that forwards to it.
    internal static CustomNode OwnerFor(Type type, Owner recorder)
        => recorder is null ? null!
        : typeof(Draw.HexSprite).IsAssignableFrom(type) ? new FieldOwner(recorder)
        : typeof(MapField).IsAssignableFrom(type) ? new LevelOwner(recorder)
        : typeof(MapLevel).IsAssignableFrom(type) ? new ContainerOwner(recorder)
        : typeof(MapContainer).IsAssignableFrom(type) || typeof(VisibilityList).IsAssignableFrom(type) || typeof(HexSpriteSelection).IsAssignableFrom(type) ? new MapOwner(recorder)
        : typeof(Session.Race).IsAssignableFrom(type) ? new RaceListOwner(recorder)
        : typeof(World.Structures.ProductionItem).IsAssignableFrom(type) ? new QueueOwner(recorder)
        : typeof(Magic.Abilities.Troop).IsAssignableFrom(type) ? new UnitsOwner(recorder)
        : typeof(Magic.Abilities.Item).IsAssignableFrom(type) ? new ItemsOwner(recorder)
        : typeof(AI.AIRecruitmentGroup).IsAssignableFrom(type) ? new RecruitmentGroupsOwner(recorder)
        : typeof(AI.Groups.AIGroupControlTarget).IsAssignableFrom(type) ? new ControlTargetsOwner(recorder)
        : typeof(AI.Groups.AIGroupProductionLocation).IsAssignableFrom(type) ? new ProductionLocationsOwner(recorder)
        : typeof(AI.Groups.AIGroupUnitProduction).IsAssignableFrom(type) ? new UnitProductionsOwner(recorder)
        : typeof(Combat.Actions.CombatAction).IsAssignableFrom(type) ? new CombatActionsOwner(recorder)
        : typeof(Commands.TokenEvent).IsAssignableFrom(type) ? new TokenEventsOwner(recorder)
        : typeof(Session.DiplomaticAction).IsAssignableFrom(type) ? new DiplomaticActionsOwner(recorder)
        : typeof(World.Movement.MoveTarget).IsAssignableFrom(type) ? new MoveTargetsOwner(recorder)
        : typeof(Events.EventLog).IsAssignableFrom(type) ? new EventLogsOwner(recorder)
        : typeof(Session.Player).IsAssignableFrom(type) ? new PlayersOwner(recorder)
        : recorder;

    // Whether the owner is the recorder or an owner that forwards to it.
    internal static bool Forwards(CustomNode? owner, Owner recorder)
        => ReferenceEquals(owner, recorder) || (owner is IForwarder { Recorder: var forwarded } && forwarded == recorder);

    internal static T Configure<T>(T value, Action<T> configure)
    {
        configure(value);
        return value;
    }

    public void Dispose()
    {
        RestoreEngine();
        try
        {
            Engine.Dispose();
        }
        finally
        {
            Engine = null!;
            GamePack = null!;
            s_services = null!;
            s_state.Clear();
            _host.Dispose();
        }
    }
}
