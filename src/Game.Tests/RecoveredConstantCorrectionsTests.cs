using System.Reflection;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Engine.Storage;
using Aow.Formats.Tree;
using Aow.Game.AI;
using Aow.Game.AI.Groups;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Animations;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;

namespace Aow.Game.Tests;

// Tests pinning the behavioral corrections ported from int19h/aow commit 80d11c9 against the
// original binary constants and jump tables in AoWEPACK.dpl and AoWTCPCK.dpl.
[Collection("Engine")]
[EngineState]
public sealed class RecoveredConstantCorrectionsTests
{
    private const byte TargetDefaultBranch = 0;
    private const byte TargetRadiusTwoBranch = 1;
    private const byte TargetRadiusOneBranch = 2;

    // Raw 27-byte index table from AoWTCPCK.dpl at 0x00428296 for spells 0x68..0x82 (104..130).
    // Jump table at 0x004282B1: 0 -> default crosshair 0x0042848B, 1 -> 0..18 loop 0x004282BD
    // (cmp [ebp-0x10], 0x13 at 0x00428395), 2 -> 0..6 loop 0x004283A4 (cmp [ebp-0x10], 7 at 0x0042847C).
    private static readonly byte[] s_rangedPathSpellJumpTable =
    [
        2, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 2,
        0, 0, 2, 0, 0, 0, 1, 0, 0, 0, 1, 2, 2,
    ];

    private sealed class PackFixture : IDisposable
    {
        private readonly IDisposable _previousPack = EngineFixture.UsePack(GamePack.Current);
        private readonly ImageLibraryManager _manager = new(null);

        internal GamePack Pack { get; }

        internal PackFixture()
        {
            Pack = EngineFixture.CreateGamePack(_manager);
            EngineFixture.SetPack(Pack);
        }

        public void Dispose()
        {
            _previousPack.Dispose();
            _manager.Dispose();
        }
    }

    private sealed class RecordingLibraryImage(CustomImageLibrary? owner) : LibraryImage(owner)
    {
        internal List<(int X, int Y)> Draws { get; } = [];

        public override void Show(int X, int Y, in LockedSurface lockedSurface) => Draws.Add((X, Y));

        public override void Show(int X, int Y, in LockedSurface lockedSurface, in ShowInfo showInfo) => Draws.Add((X, Y));
    }

    private sealed class ProbeDefender(CustomNode? owner, DamageTypes immunities, DamageTypes protections) : Troop(owner)
    {
        public override int GetHitPoints() => 20;

        public override int GetDefense() => 0;

        public override int GetResistance() => 0;

        public override DamageTypes GetImmunityTypes() => immunities;

        public override DamageTypes GetProtectionTypes() => protections;
    }

    private sealed class PlacedUnitHexSprite(CustomNode? owner, sbyte hexX, sbyte hexY) : TacticalBattleUnitHexSprite(owner)
    {
        public override sbyte HexX => hexX;

        public override sbyte HexY => hexY;

        public override sbyte HexLevel => 0;

        public override void Deactivate()
        {
        }
    }

    private sealed class DecayUnit(CustomNode? owner) : TacticalBattleUnit(owner)
    {
        public override bool GetAbilityEnabled(AbilityId ability) => ability == AbilityId.Decay;

        public override void KillUnit()
        {
        }
    }

    private sealed class BloodlessTroop(CustomNode? owner) : Troop(owner)
    {
        private int _hitPoints = 5;

        public override BloodType BloodType => BloodType.None;

        public override int GetHitPoints() => _hitPoints;

        public override void SetHitPoints(sbyte value) => _hitPoints = value;
    }

    private sealed class LocatedUnitList(MapCoordinate location) : UnitList(null)
    {
        public override MapCoordinate GetLocation() => location;
    }

    private sealed class ProbeDefenseStructure(CustomNode? owner, PlayerId ownerPlayer, int requiredStrength) : Structure(owner), IFieldOwner
    {
        public override int GetShowPriority() => 0;

        public PlayerId? GetFieldPlayer(MapFieldVisit visit) => ownerPlayer;

        public override DefensePriority? GetDefensePriority(MapFieldVisit visit) => DefensePriority.Low;

        public override bool GetDefenseRequirements(PlayerId? player, ref DefenseRequirements requirements, MapFieldVisit visit)
        {
            requirements.Strength = requiredStrength;
            return true;
        }

        // The probe has no structure resource and no test places an army on its field.
        public override void ArmyPlaced(ArmyHexSprite sprite, MapFieldVisit visit)
        {
        }

        public override void ArmyRemoved(ArmyHexSprite sprite, MapFieldVisit visit)
        {
        }

        public override void ArmyChanged(ArmyHexSprite sprite, MapFieldVisit visit)
        {
        }
    }

    private sealed class CountingDefenseControl(CustomNode? owner) : AIGroupDefenseControl(owner)
    {
        internal List<int> StatesVisited { get; } = [];

        public override bool Process()
        {
            StatesVisited.Add(State);
            return base.Process();
        }
    }

    private sealed class TranslateRecordingTroop(CustomNode? owner) : Troop(owner)
    {
        internal bool HasBeenVisitedByTranslate { get; private set; }

        public override void PersistFields(IPersister persister)
        {
            if (persister.Translating())
            {
                HasBeenVisitedByTranslate = true;
            }

            base.PersistFields(persister);
        }
    }

    private sealed class PreviewFlagPersister(GameEngine engine, bool loading, bool preview) : IPersister
    {
        public bool Loading => loading;

        public bool Preview => preview;

        public IPersistableFactory Factory { get; } = new EnginePersistableFactory(engine);

        public bool Has(string name) => false;

        public int Int32(string name, int value, int fallback = 0) => value;

        public byte Byte(string name, byte value, byte fallback = 0) => value;

        public int SByte(string name, int value, int fallback = 0) => value;

        public int UInt16(string name, int value, int fallback = 0) => value;

        public int Int16(string name, int value, int fallback = 0) => value;

        public uint UInt32(string name, uint value, uint fallback = 0) => value;

        public TEnum Enum<TEnum>(string name, TEnum value, TEnum fallback = default) where TEnum : struct, Enum => value;

        public F Set<F>(string name, F value) where F : unmanaged, Enum => value;

        public bool Boolean(string name, bool value) => value;

        public string String(string name, string value) => value;

        public void Lines(string name, IList<string> lines)
        {
        }

        public void LinesWithObjects(string name, IList<string> lines, IList<int> objects)
        {
        }

        public void Bytes(string name, Span<byte> data)
        {
        }

        public int RawInt32(string name, int value) => value;

        public byte RawByte(string name, byte value) => value;

        public int RawSByte(string name, int value) => value;

        public bool RawBool(string name, bool value) => value;

        public void BitArray(string name, int count, Span<byte> bits)
        {
        }

        public BitListImage? BitList(string name, BitListImage value) => value;

        public float Single(string name, float value) => value;

        public byte[]? Blob(string name, byte[] data) => data;

        public void SBytePairs(string name, IList<(sbyte First, sbyte Second)> pairs)
        {
        }

        public void ImageSequences(string name, IList<IReadOnlyList<SequenceLayer>?> entries)
        {
        }

        public void Object(string name, IPersistable objectValue)
        {
        }

        public IPersistable? Created(string name, IPersistable? objectValue) => objectValue;

        public T? Created<T>(string name, T? objectValue) where T : class, IPersistable => objectValue;

        public IPersistable? CreatedSlot(string name, int slot, IPersistable? objectValue) => objectValue;

        public T? CreatedSlot<T>(string name, int slot, T? objectValue) where T : class, IPersistable => objectValue;

        public void ObjectSlot(string name, int slot, IPersistable objectValue)
        {
        }

        public void Skip(string name)
        {
        }

        public int Int32List(string name, IList<int> items, int defaultValue) => defaultValue;

        public byte ByteList(string name, IList<byte> items, byte defaultValue) => defaultValue;

        public void Children(string name, IChildCollection children)
        {
        }

        public void Grid(string name, int width, int height, IReadOnlyList<IPersistable> fields, Action<int>? visited = null)
        {
        }

        public void CreatedSequence(string name, IChildCollection items)
        {
        }

        public byte[] NestedDocument(string name, string profile, byte[] image) => image;

        public int Reference(string name, string domain, int key, int fallback = 0) => key;

        public void Record(string name, Action<IPersister> body)
        {
        }

        public void List<T>(string name, IList<T> items, Func<IItemSlot, T, T> transfer)
        {
        }
    }

    private sealed class RecordingGamePack() : GamePack(null, holder: EngineFixture.Engine)
    {
        internal bool PersistFieldsCalled { get; private set; }

        public override void PersistFields(IPersister persister) => PersistFieldsCalled = true;
    }

    private static MapLevel AttachSingleLevel(GameMap map, int width, int height)
    {
        MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = map };
        MapLevel level = new(container);
        level.CreateMapFieldList(width, height);
        container.Width = width;
        container.Height = height;
        container.LevelCount = 1;
        map.MapContainer = container;
        return level;
    }

    // AoWEPACK/inc/AIGroup.pas:512. AoWEPACK.dpl 0x55737CA0 holds 0x12 (Done | Split).
    [Fact]
    public void AIGroupNewTurnClearsDoneAndSplitFlags()
    {
        const byte binaryMask = 0x12;
        Assert.Equal(binaryMask, (byte)(AIGroupStatuses.Done | AIGroupStatuses.Split));

        AIGroup group = new(null) { Holder = EngineFixture.Engine, Player = new PlayerId(2) };
        AIGroupStatuses initial = AIGroupStatuses.Activated | AIGroupStatuses.Done | AIGroupStatuses.Changed | AIGroupStatuses.Split;
        group.Status = initial;

        group.NewTurn(new PlayerId(3));
        Assert.Equal(initial, group.Status);

        group.NewTurn(new PlayerId(2));
        Assert.Equal(initial & ~(AIGroupStatuses)binaryMask, group.Status);
        Assert.False(group.Status.Contains(AIGroupStatuses.Done));
        Assert.False(group.Status.Contains(AIGroupStatuses.Split));
        Assert.True(group.Status.Contains(AIGroupStatuses.Activated));
        Assert.True(group.Status.Contains(AIGroupStatuses.Changed));
    }

    // AoWEPACK/inc/AIGroup.pas:512. Drives the real AIGroupControl split path across a turn
    // boundary so a group that split on turn 1 can split again on turn 2 after a failed move.
    [Fact]
    public void AIGroupNewTurnAllowsResplitAcrossTurnBoundary()
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        _ = AttachSingleLevel(map, width: 8, height: 8);
        using IDisposable mapScope = EngineFixture.UseMap(map);

        map.AIGroupManager!.RegisterAIGroupClasses([AIGroupClass.Of<NormalAIGroup>()]);
        PlayerId player = new(1);
        PlayerId otherPlayer = new(2);
        AIGroup group = map.AIGroupManager.CreateGroup(player, relation: 0, behavior: GroupBehavior.Normal)
            ?? throw new InvalidOperationException("NormalAIGroup creation returned null.");

        LocatedUnitList leaderUnitList = new(new MapCoordinate(2, 2, 0)) { Holder = EngineFixture.Engine };
        LocatedUnitList firstStragglerUnitList = new(new MapCoordinate(4, 2, 0)) { Holder = EngineFixture.Engine };
        LocatedUnitList secondStragglerUnitList = new(new MapCoordinate(5, 2, 0)) { Holder = EngineFixture.Engine };

        Troop leaderTroop = new(leaderUnitList) { UnitId = 1 };
        Troop firstStragglerTroop = new(firstStragglerUnitList) { UnitId = 2 };
        Troop secondStragglerTroop = new(secondStragglerUnitList) { UnitId = 3 };
        _ = group.AddUnit(leaderTroop);
        _ = group.AddUnit(firstStragglerTroop);

        using AIGroupControl control = group.CreateGroupControl();
        control.Activate();
        PropertyInfo locationProperty = typeof(AIGroupControl).GetProperty(nameof(AIGroupControl.Location), bindingAttr: BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("AIGroupControl.Location is missing.");
        locationProperty.SetValue(control, value: group.GetLocation());

        // Turn 1: a failed move splits firstStragglerTroop into a new group and marks Split.
        control.MoveExecutor!.Status = AIMoveExecutorStatus.Failed;
        control.MoveExecutorDone(control.MoveExecutor);

        Assert.Equal(2, map.AIGroupManager.Groups.Count);
        Assert.Same(leaderTroop, Assert.Single(group.Units));
        Assert.True(group.Status.Contains(AIGroupStatuses.Split));
        Assert.False(group.Status.Contains(AIGroupStatuses.Done));

        // Same turn: with Split still set, a second failed move with a straggler marks Done instead of splitting.
        _ = group.AddUnit(secondStragglerTroop);
        control.MoveExecutor.Status = AIMoveExecutorStatus.Failed;
        control.MoveExecutorDone(control.MoveExecutor);

        Assert.Equal(2, map.AIGroupManager.Groups.Count);
        Assert.Equal(2, group.Units.Count);
        Assert.True(group.Status.Contains(AIGroupStatuses.Done));
        Assert.Equal(-1, control.State);

        // Turn boundary for another player leaves both Done and Split untouched.
        EngineMessage.InitializeMessage(out EngineMessage otherTurnMessage, messageId: 537_001_986, sender: map);
        otherTurnMessage.Payload = Session.MsgArgIds.FromPlayer(otherPlayer);
        map.SendMessage(ref otherTurnMessage, sender: map);

        Assert.True(group.Status.Contains(AIGroupStatuses.Done));
        Assert.True(group.Status.Contains(AIGroupStatuses.Split));

        // Turn boundary for the group's player broadcasts emNewTurn through StrategicMap and AIGroupManager.
        EngineMessage.InitializeMessage(out EngineMessage playerTurnMessage, messageId: 537_001_986, sender: map);
        playerTurnMessage.Payload = Session.MsgArgIds.FromPlayer(player);
        map.SendMessage(ref playerTurnMessage, sender: map);

        Assert.False(group.Status.Contains(AIGroupStatuses.Done));
        Assert.False(group.Status.Contains(AIGroupStatuses.Split));

        // Turn 2: a failed move splits secondStragglerTroop into a third group instead of marking Done.
        control.State = 0;
        control.MoveExecutor.Status = AIMoveExecutorStatus.Failed;
        control.MoveExecutorDone(control.MoveExecutor);

        Assert.Equal(3, map.AIGroupManager.Groups.Count);
        Assert.Same(leaderTroop, Assert.Single(group.Units));
        Assert.True(group.Status.Contains(AIGroupStatuses.Split));
        Assert.False(group.Status.Contains(AIGroupStatuses.Done));
        Assert.Equal(0, control.State);

        _ = group.Release();
    }

    // AoWEPACK/inc/AIGroup.pas:1811. AoWEPACK.dpl 0x55739F70 holds 0x05 (Produce | OptimizeLocation).
    [Fact]
    public void AIGroupDefenseControlStartsWithProduceAndOptimizeLocationModes()
    {
        const byte binaryMode = 0x05;
        Assert.Equal(binaryMode, (byte)(AIGroupDefenseControl.Modes.Produce | AIGroupDefenseControl.Modes.OptimizeLocation));

        using AIGroupDefenseControl control = new(null) { Holder = EngineFixture.Engine };
        Assert.Equal((AIGroupDefenseControl.Modes)binaryMode, control.Mode);
        Assert.Equal(AIGroupDefenseControl.GroupDefendMode.Wait, control.DefendMode);
    }

    // AoWEPACK/inc/AIGroup.pas:1811,1834. Runs AIGroupDefenseControl in Wait mode with a non-empty
    // defender list through MainProcess to completion, verifying it finishes in two Process steps
    // (state 0 -> state 1 -> Done) and runs GroupDefenseSelector once.
    [Fact]
    public void AIGroupDefenseControlWaitModeCompletesWithoutRerunningSelector()
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        MapLevel level = AttachSingleLevel(map, width: 8, height: 8);
        using IDisposable mapScope = EngineFixture.UseMap(map);

        map.AIGroupManager!.RegisterAIGroupClasses([AIGroupClass.Of<PatrolAIGroup>()]);
        PlayerId ownerPlayer = PlayerId.Independent;
        AIGroup group = map.AIGroupManager.CreateGroup(ownerPlayer, relation: 0, behavior: GroupBehavior.Patrol)
            ?? throw new InvalidOperationException("PatrolAIGroup creation returned null.");

        LocatedUnitList defenderUnitList = new(new MapCoordinate(3, 3, 0)) { Holder = EngineFixture.Engine };
        Troop defenderTroop = new(defenderUnitList) { UnitId = 1 };
        defenderTroop.UnitStatus |= UnitStatuses.Activated;
        defenderTroop.OffensiveStrengths[(int)DamageType.Physical] = 20;
        defenderTroop.DefensiveStrength = 3;
        _ = group.AddUnit(defenderTroop);

        MapField field = level.GetField(3, 3)
            ?? throw new InvalidOperationException("Strategic map field (3,3) is missing.");
        _ = new ProbeDefenseStructure(field, ownerPlayer: ownerPlayer, requiredStrength: 100);
        field.FieldFlags |= MapField.OwnerFlag;

        using AIGroupControl groupControl = group.CreateGroupControl();
        PropertyInfo locationProperty = typeof(AIGroupControl).GetProperty(nameof(AIGroupControl.Location), bindingAttr: BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("AIGroupControl.Location is missing.");
        locationProperty.SetValue(groupControl, value: group.GetLocation());

        PropertyInfo executorStatusProperty = typeof(AIExecutor).GetProperty(nameof(AIExecutor.Status), bindingAttr: BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("AIExecutor.Status is missing.");
        executorStatusProperty.SetValue(map.AIExecutor, value: AIExecutorStatuses.Enabled | AIExecutorStatuses.Executing);

        using CountingDefenseControl defenseControl = new(null)
        {
            Holder = EngineFixture.Engine,
            DefendMode = AIGroupDefenseControl.GroupDefendMode.Wait,
        };
        _ = defenseControl.Activate(groupControl);

        bool isStillBusy = defenseControl.MainProcess();

        GroupDefenseSelector selector = defenseControl.Selector;
        Assert.False(isStillBusy);
        Assert.Equal(-1, defenseControl.State);
        Assert.Equal([0, 1], defenseControl.StatesVisited);
        Assert.Equal(1, selector.Defenders.Count);
        Assert.Same(defenderTroop, selector.Defenders[0]);
        Assert.Equal(30, map.AIExecutor.ProcessTimeElapsed);
        Assert.True(group.Status.Contains(AIGroupStatuses.Done));
        Assert.Equal(-1, groupControl.State);

        _ = group.Release();
    }

    // AoWEPACK/inc/AoWAb.PAS:2002. AoWEPACK.dpl 0x55768614 holds 0x0101 (Fire | Wall).
    [Fact]
    public void WallCrushingGetDamageValueUsesFireAndWallDamageTypes()
    {
        const ushort binaryDamageMask = 0x01_01;
        Assert.Equal(binaryDamageMask, (ushort)(DamageTypes.Fire | DamageTypes.Wall));

        using PackFixture pack = new();
        using WallCrushingAbility ability = new(null, holder: EngineFixture.Engine);
        Troop attacker = new(null) { Holder = EngineFixture.Engine };
        // Every normal Troop has Wall immunity by default. With [dtFire, dtWall], a Wall-immune
        // defender still takes Fire damage, Fire protection halves it, and Fire | Wall immunity zeroes it.
        ProbeDefender wallImmuneOnly = new(null, immunities: DamageTypes.Wall, protections: DamageTypes.None) { Holder = EngineFixture.Engine };
        ProbeDefender wallImmuneFireProtected = new(null, immunities: DamageTypes.Wall, protections: DamageTypes.Fire) { Holder = EngineFixture.Engine };
        ProbeDefender fireAndWallImmune = new(null, immunities: DamageTypes.Fire | DamageTypes.Wall, protections: DamageTypes.None) { Holder = EngineFixture.Engine };

        int expectedFull = AbilityRules.StatisticsToLimitedDamageValue(6, damage: 6, damageTypes: (DamageTypes)binaryDamageMask, maximum: 20, defense: 0, resistance: 0, immunityTypes: DamageTypes.Wall, protectionTypes: DamageTypes.None);
        int expectedProtected = AbilityRules.StatisticsToLimitedDamageValue(6, damage: 6, damageTypes: (DamageTypes)binaryDamageMask, maximum: 20, defense: 0, resistance: 0, immunityTypes: DamageTypes.Wall, protectionTypes: DamageTypes.Fire);
        Assert.True(expectedFull > expectedProtected);
        Assert.True(expectedProtected > 0);
        Assert.Equal(expectedFull, ability.GetDamageValue(attacker, defender: wallImmuneOnly));
        Assert.Equal(expectedProtected, ability.GetDamageValue(attacker, defender: wallImmuneFireProtected));
        Assert.Equal(0, ability.GetDamageValue(attacker, defender: fireAndWallImmune));
    }

    // AoWEPACK/inc/AoWAb.PAS:2811. AoWEPACK.dpl 0x5576A208 holds 0x0041 (Unit | UseItem).
    [Fact]
    public void WebAbilitySelectionTypesIncludeUnitAndUseItem()
    {
        const ushort binarySelectionMask = 0x00_41;
        Assert.Equal(binarySelectionMask, (ushort)(AbilitySelectionTypes.Unit | AbilitySelectionTypes.UseItem));

        using PackFixture pack = new();
        using WebAbility ability = new(null, holder: EngineFixture.Engine);
        Assert.Equal((AbilitySelectionTypes)binarySelectionMask, ability.SelectionTypes);
    }

    // AoWEPACK/inc/AoWAb.PAS:5091. AoWEPACK.dpl 0x5576FDF4 holds 0x0201 (Unit | Editor).
    // CharmAbility inherits SelectionTypes from CommandAbility (AoWEPACK.dpl 0x55770727).
    [Fact]
    public void CommandAbilitySelectionTypesIncludeUnitAndEditor()
    {
        const ushort binarySelectionMask = 0x02_01;
        Assert.Equal(binarySelectionMask, (ushort)(AbilitySelectionTypes.Unit | AbilitySelectionTypes.Editor));

        using PackFixture pack = new();
        using CommandAbility ability = new(null!, holder: EngineFixture.Engine);
        Assert.Equal((AbilitySelectionTypes)binarySelectionMask, ability.SelectionTypes);
        Assert.False(ability.SelectionTypes.Contains(AbilitySelectionTypes.UseItem));

        using CharmAbility charm = new(null!, holder: EngineFixture.Engine);
        Assert.Equal((AbilitySelectionTypes)binarySelectionMask, charm.SelectionTypes);
    }

    // AoWEPACK/inc/Army.PAS:4087. AoWEPACK.dpl 0x55793AA8 holds 0x0100 (Wall), masked out of 0x03FF (dtAll).
    [Fact]
    public void SelectedArmyOutputGroupInfoExcludesWallNotNonSpecific()
    {
        const ushort binaryAllMask = 0x03_FF;
        const ushort binaryExcludedMask = 0x01_00;
        const ushort expectedMask = binaryAllMask & unchecked((ushort)~binaryExcludedMask);
        Assert.Equal(expectedMask, (ushort)(AbilityRules.AllDamageTypes & ~DamageTypes.Wall));

        Troop troop = new(null) { Holder = EngineFixture.Engine };
        troop.UnitStatus |= UnitStatuses.Activated;
        Span<byte> offensiveStrengths = troop.OffensiveStrengths;
        offensiveStrengths[(int)DamageType.Wall] = 50;
        offensiveStrengths[(int)DamageType.NonSpecific] = 7;
        troop.DefensiveStrength = 3;

        ArmyHexSprite armyHexSprite = new(null) { Holder = EngineFixture.Engine };
        Army army = armyHexSprite.Army ?? throw new InvalidOperationException("ArmyHexSprite.Army is null.");
        _ = army.AddUnit(troop);

        using SelectedArmy selectedArmy = new(EngineFixture.Engine);
        _ = selectedArmy.MoveSettingsList.AddChild(new MoveSettings(null) { Holder = EngineFixture.Engine, MoveObject = armyHexSprite });
        MemberNames.Field(typeof(MoveSelector), name: nameof(MoveSelector.CurrentMove))!.SetValue(selectedArmy, value: 0);

        List<string> messages = [];
        void Handler(object? sender, DebugMessageEventArgs args) => messages.Add(args.Info.Text);
        EngineFixture.Engine.DebugMessageWritten += Handler;
        try
        {
            selectedArmy.OutputGroupInfo();
        }
        finally
        {
            EngineFixture.Engine.DebugMessageWritten -= Handler;
        }

        // With Wall excluded (0x02FF), max offensive strength is NonSpecific (7) -> (7 + 10) * 3 = 51.
        // Under the old NonSpecific exclusion, Wall (50) yields (50 + 10) * 3 = 180.
        Assert.Contains("Army strength: 51", collection: messages);
        Assert.DoesNotContain("Army strength: 180", collection: messages);
    }

    // AoWEPACK/inc/Ability.PAS:199. AoWEPACK.dpl 0x5574CC28 masks [smRead, smTextOnly, smPreview] (0x0D).
    [Fact]
    public void GamePackMainPersistSkipsDictionaryTranslationOnPreviewLoad()
    {
        string temporaryDirectory = Path.Combine(EngineFixture.Root, $"preview-test-{Guid.NewGuid():N}");
        string dictionaryDirectory = Path.Combine(temporaryDirectory, "Dict");
        _ = Directory.CreateDirectory(dictionaryDirectory);
        string dictionaryPath = Path.Combine(dictionaryDirectory, "Release.mld");
        // Write invalid bytes so attempting to open and parse the dictionary throws.
        File.WriteAllBytes(dictionaryPath, bytes: [0xDE, 0xAD, 0xBE, 0xEF]);

        string previousStartup = EngineFixture.Engine.StartupDirectory;
        try
        {
            EngineFixture.Engine.StartupDirectory = temporaryDirectory + Path.DirectorySeparatorChar;
            using RecordingGamePack pack = new();

            PreviewFlagPersister previewPersister = new(EngineFixture.Engine, loading: true, preview: true);
            pack.MainPersist(previewPersister);
            Assert.True(pack.PersistFieldsCalled);

            PreviewFlagPersister fullLoadPersister = new(EngineFixture.Engine, loading: true, preview: false);
            _ = Assert.ThrowsAny<Exception>(() => pack.MainPersist(fullLoadPersister));
        }
        finally
        {
            EngineFixture.Engine.StartupDirectory = previousStartup;
            if (File.Exists(dictionaryPath))
            {
                File.Delete(dictionaryPath);
            }

            if (Directory.Exists(dictionaryDirectory))
            {
                Directory.Delete(dictionaryDirectory);
            }

            if (Directory.Exists(temporaryDirectory))
            {
                Directory.Delete(temporaryDirectory);
            }
        }
    }

    // AoWEPACK/inc/Combat.pas:1386 (local U declared at 1383). AoWEPACK.dpl 0x5572527C masks
    // [smRead, smCompare] (0x41), so the original translate stream enters the load branch with an
    // uninitialized local and replaces FUnit. The port keeps the in-place visit on
    // TranslatePersister (docs/specs/deviations.md, issue 439).
    [Fact]
    public void CombatUnitPersistFieldsKeepsTroopDuringTranslateVisit()
    {
        using CombatUnit combatUnit = new(null) { Holder = EngineFixture.Engine };
        TranslateRecordingTroop troop = new(null) { Holder = EngineFixture.Engine };
        combatUnit.SetUnit(troop);
        Assert.Same(troop, combatUnit.Troop);

        using TranslateVisit visit = new(EngineFixture.Engine);
        visit.Object(combatUnit, id: 0);

        Assert.True(troop.HasBeenVisitedByTranslate);
        Assert.Same(troop, combatUnit.Troop);
    }

    // AoWEPACK/inc/Hero.PAS:2440. AoWEPACK.dpl 0x5578A364 masks [smRead, smSetupCompare, smCompare] (0x61),
    // so TTranslateStorageStream ([smRead, smTextOnly, smTranslate] = 0x15) enters the registration loop.
    [Fact]
    public void HeroControlPersistFieldsMarksHeroesRegisteredDuringTranslateVisit()
    {
        using Hero hero = new(null) { Holder = EngineFixture.Engine };
        using HeroControl heroControl = new(null) { Holder = EngineFixture.Engine };
        hero.Registered = false;
        _ = heroControl.Heroes.AddChild(hero);
        Assert.False(hero.Registered);

        using TranslateVisit visit = new(EngineFixture.Engine);
        visit.Object(heroControl, id: 0);

        Assert.True(hero.Registered);
    }

    // AoWEPACK/GlobalEnchantmentSpells.pas:1468. AoWEPACK.dpl 0x557F22FC holds 0x08 (TwinkleModes.Implode).
    [Fact]
    public void LifeMasteryPlacesImplodeTwinkleAnimation()
    {
        const byte binaryTwinkleMode = 0x08;
        Assert.Equal(binaryTwinkleMode, (byte)TwinkleModes.Implode);

        using PackFixture packFixture = new();
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        _ = AttachSingleLevel(map, width: 8, height: 8);
        using IDisposable mapScope = EngineFixture.UseMap(map);

        LifeMastery spell = new(null, holder: EngineFixture.Engine);
        packFixture.Pack.SpellControl.RegisterSpell(spell);
        ImageSequence sequence = new(spell.CastImages);
        _ = spell.CastImages.Add(sequence);

        LocatedUnitList holder = new(new MapCoordinate(2, 3, 0)) { Holder = EngineFixture.Engine };
        Troop caster = new(holder);
        SpellTokenEvent tokenEvent = new(null!) { Holder = EngineFixture.Engine };

        _ = spell.ExecuteTokenEvent(tokenEvent, source: caster, executeCount: 1);

        TwinkleAnimation? twinkle = null;
        for (int index = 0; index < map.DynamicFixedVisibleHexSprite.Count; index++)
        {
            if (map.DynamicFixedVisibleHexSprite[index] is TwinkleAnimation placed)
            {
                twinkle = placed;
                break;
            }
        }

        Assert.NotNull(twinkle);
        Assert.Equal((TwinkleModes)binaryTwinkleMode, twinkle.Mode);
    }

    // AoWEPACK/GlobalTargetSpells.pas:1965. AoWEPACK.dpl 0x557A1398 holds 25.0f (0x41C80000).
    [Fact]
    public void VortexShowAnimationUsesRadiusFactorTwentyFive()
    {
        float binaryFactor = BitConverter.Int32BitsToSingle(0x41C8_0000);
        Assert.Equal(25.0f, binaryFactor);

        using PackFixture packFixture = new();
        StrategicMap map = new(null, holder: EngineFixture.Engine) { InitialRandomSeed = 12_345 };
        using IDisposable mapScope = EngineFixture.UseMap(map);

        CustomImageLibrary library = new(null);
        RecordingLibraryImage image = new(library);
        library.Add(image);

        Vortex spell = new(null, holder: EngineFixture.Engine);
        packFixture.Pack.SpellControl.RegisterSpell(spell);
        ImageSequence sequence = new(spell.CastImages);
        PropertyInfo imageLibraryProperty = typeof(ImageSequence).GetProperty(nameof(ImageSequence.ImageLibrary), bindingAttr: BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("ImageSequence.ImageLibrary is missing.");
        imageLibraryProperty.SetValue(sequence, value: library);
        sequence.ImageIndex = 0;
        _ = spell.CastImages.Add(sequence);

        MemberNames.Field(typeof(GameEngine), name: nameof(GameEngine.AnimationDetail))!.SetValue(EngineFixture.Engine, value: 0);

        using VortexTokenEvent vortex = new(null) { Holder = EngineFixture.Engine };
        vortex.SetLocation(new MapCoordinate(4, 4, 0));
        Animation animation = new(null) { Holder = EngineFixture.Engine, FrameCounter = 60 };
        vortex.CurrentAnimation = animation;

        LockedSurface surface = default;
        int savedSeed = DelphiRandom.RandSeed;
        try
        {
            vortex.ShowAnimation(animation, pixelXSurface: 0, pixelYSurface: 0, lockedSurface: surface);
        }
        finally
        {
            DelphiRandom.RandSeed = savedSeed;
        }

        Assert.NotEmpty(image.Draws);

        // Compute the first drawn coordinate for i = 0 with the binary factor 25.0f versus the old 35.0f.
        HexGeometry.HexToPixel(4, 4, out int pixelX, out int pixelY);
        int expectedAngleDegrees = 20 + (animation.FrameCounter / 5);
        int firstDirection;
        savedSeed = DelphiRandom.RandSeed;
        try
        {
            DelphiRandom.RandSeed = map.InitialRandomSeed;
            firstDirection = DelphiRandom.Random(360);
        }
        finally
        {
            DelphiRandom.RandSeed = savedSeed;
        }

        float angle = (float)(-(firstDirection + expectedAngleDegrees) * Math.PI / 180.0);
        int expectedRadius = DelphiRounding.Round((2.997 - Math.Log(1.0)) * binaryFactor) + 18;
        int oldRadius = DelphiRounding.Round((2.997 - Math.Log(1.0)) * 35.0) + 18;
        int expectedX = pixelX + DelphiRounding.Round(Math.Cos(angle) * expectedRadius) + 16;
        int expectedY = pixelY - (DelphiRounding.Round(Math.Sin(angle) * expectedRadius / 1.75) - 16);
        int oldX = pixelX + DelphiRounding.Round(Math.Cos(angle) * oldRadius) + 16;

        Assert.Equal((expectedX, expectedY), image.Draws[0]);
        Assert.NotEqual(oldX, image.Draws[0].X);
    }

    // AoWTCPCK/AoWTC.pas:2679,2681. AoWTCPCK.dpl 0x004206EC holds 0.1 (cd cc cc cc cc cc cc cc fb 3f).
    [Fact]
    public void TacticalBattleUnitDecayCometsUseZeroPointOneSpeedScale()
    {
        const double binaryScale = 0.1;
        CombatMap combatMap = new(null, holder: EngineFixture.Engine);
        _ = AttachSingleLevel(combatMap, width: 8, height: 8);
        using IDisposable combatScope = EngineFixture.UseCombatMap(combatMap);

        Battle battle = new(null) { Holder = EngineFixture.Engine };
        BloodlessTroop troop = new(null) { Holder = EngineFixture.Engine };
        troop.SetHitPoints(1);
        DecayUnit unit = new(null) { Holder = EngineFixture.Engine, Combat = battle };
        unit.SetUnit(troop);
        PlacedUnitHexSprite sprite = new(null, hexX: 2, hexY: 2) { Holder = EngineFixture.Engine };
        sprite.Initialize(unit);

        const int seed = 77_777;
        int savedSeed = DelphiRandom.RandSeed;
        try
        {
            DelphiRandom.RandSeed = seed;
            _ = unit.ExecuteDamage(damage: 10);
        }
        finally
        {
            DelphiRandom.RandSeed = savedSeed;
        }

        List<BattleEffectSprite> decayComets = [.. combatMap.Effects.Where(effect => effect.EffectType == BattleEffectType.DecayComet)];
        Assert.Equal(10, decayComets.Count);
        BattleEffectSprite firstEffect = decayComets[0];

        // Reproduce the exact first arc step for the first decay comet using the binary 0.1 scale.
        HexGeometry.HexToPixel(2, 2, out int startX, out int startY);
        using Point3DList expectedPath = new();
        Point3D expectedStart = new() { X = startX + 16, Y = startY + 8 };
        expectedPath.Add(expectedStart);
        using Point3DList oldPath = new();
        Point3D oldStart = new() { X = startX + 16, Y = startY + 8 };
        oldPath.Add(oldStart);

        savedSeed = DelphiRandom.RandSeed;
        try
        {
            DelphiRandom.RandSeed = seed;
            // MakeHitBlood consumes two Random(10) draws before the DecayComet loop starts.
            _ = DelphiRandom.Random(10);
            _ = DelphiRandom.Random(10);
            float speed = (float)((DelphiRandom.Random(50) + 50) * binaryScale);
            float verticalSpeed = (float)((DelphiRandom.Random(25) + 25) * binaryScale);
            int angle = DelphiRandom.Random(360);
            float z = 0;
            EffectPaths.MakeArcPath(expectedStart.X, expectedStart.Y - expectedStart.Z, angle: angle, z: ref z, speed: speed, vz: ref verticalSpeed, gravity: 1.5f, list: expectedPath);

            DelphiRandom.RandSeed = seed;
            _ = DelphiRandom.Random(10);
            _ = DelphiRandom.Random(10);
            float oldSpeed = (float)((DelphiRandom.Random(50) + 50) * 0.05);
            float oldVerticalSpeed = (float)((DelphiRandom.Random(25) + 25) * 0.05);
            int oldAngle = DelphiRandom.Random(360);
            float oldZ = 0;
            EffectPaths.MakeArcPath(oldStart.X, oldStart.Y - oldStart.Z, angle: oldAngle, z: ref oldZ, speed: oldSpeed, vz: ref oldVerticalSpeed, gravity: 1.5f, list: oldPath);
        }
        finally
        {
            DelphiRandom.RandSeed = savedSeed;
        }

        Assert.True(firstEffect.Path.Count >= expectedPath.Count);
        for (int index = 0; index < expectedPath.Count; index++)
        {
            Point3D expectedPoint = expectedPath[index]!;
            Point3D actualPoint = firstEffect.Path[index]!;
            Assert.Equal(expectedPoint.X, actualPoint.X);
            Assert.Equal(expectedPoint.Y, actualPoint.Y);
            Assert.Equal(expectedPoint.Z, actualPoint.Z);
        }

        Assert.NotEqual(oldPath.Count, expectedPath.Count);
    }

    // AoWTCPCK/AoWTC.pas:4064,4066. AoWTCPCK.dpl 0x0042414C holds 0.1 (cd cc cc cc cc cc cc cc fb 3f).
    [Fact]
    public void CorpseGeyserWaterUsesZeroPointOneSpeedScale()
    {
        const double binaryScale = 0.1;
        CombatMap combatMap = new(null, holder: EngineFixture.Engine);
        MapLevel level = AttachSingleLevel(combatMap, width: 8, height: 8);
        using IDisposable combatScope = EngineFixture.UseCombatMap(combatMap);

        MapField field = level.GetField(3, 3)
            ?? throw new InvalidOperationException("Combat map field (3,3) is missing.");
        TacticalBattleCorpseHexSprite corpse = new(field)
        {
            Unit = new TacticalBattleUnit(null) { Holder = EngineFixture.Engine },
            UnitGraphics = new UnitGraphicsResource(null) { Holder = EngineFixture.Engine },
        };

        MapFieldMessage message = new() { MessageId = 200_713, HexNumber = 0 };
        MapFieldMessageParameters parameters = message.Param;
        parameters[1] = 0;
        message.Param = parameters;

        const int seed = 88_888;
        int savedSeed = DelphiRandom.RandSeed;
        try
        {
            DelphiRandom.RandSeed = seed;
            corpse.MapFieldMessageProc(ref message);
        }
        finally
        {
            DelphiRandom.RandSeed = savedSeed;
        }

        Assert.NotEmpty(combatMap.Effects);
        BattleEffectSprite firstEffect = combatMap.Effects[0];
        Assert.Equal(BattleEffectType.GeyserWater, firstEffect.EffectType);

        HexGeometry.HexToPixel(3, 3, out int startX, out int startY);
        using Point3DList expectedPath = new();
        using Point3DList oldPath = new();
        savedSeed = DelphiRandom.RandSeed;
        try
        {
            DelphiRandom.RandSeed = seed;
            int particleCount = DelphiRandom.Random(6) + 25;
            float speed = (float)((DelphiRandom.Random(10) + 10) * binaryScale);
            float verticalSpeed = (float)((DelphiRandom.Random(50) + 50) * binaryScale);
            float z = 0;
            EffectPaths.MakeArcPath(startX + 16, startY + 16, angle: 360 / particleCount, z: ref z, speed: speed, vz: ref verticalSpeed, gravity: 0.5f, list: expectedPath);

            DelphiRandom.RandSeed = seed;
            int oldParticleCount = DelphiRandom.Random(6) + 25;
            float oldSpeed = (float)((DelphiRandom.Random(10) + 10) * 0.05);
            float oldVerticalSpeed = (float)((DelphiRandom.Random(50) + 50) * 0.05);
            float oldZ = 0;
            EffectPaths.MakeArcPath(startX + 16, startY + 16, angle: 360 / oldParticleCount, z: ref oldZ, speed: oldSpeed, vz: ref oldVerticalSpeed, gravity: 0.5f, list: oldPath);
        }
        finally
        {
            DelphiRandom.RandSeed = savedSeed;
        }

        Assert.Equal(expectedPath.Count, firstEffect.Path.Count);
        for (int index = 0; index < expectedPath.Count; index++)
        {
            Point3D expectedPoint = expectedPath[index]!;
            Point3D actualPoint = firstEffect.Path[index]!;
            Assert.Equal(expectedPoint.X, actualPoint.X);
            Assert.Equal(expectedPoint.Y, actualPoint.Y);
            Assert.Equal(expectedPoint.Z, actualPoint.Z);
        }

        Assert.NotEqual(oldPath.Count, expectedPath.Count);
    }

    // AoWTCPCK/AoWTC.pas:4897,4904. AoWTCPCK.dpl index table at 0x00428296 routes spells 124 and 128
    // to the 0..18 (19-hex) loop at 0x004282BD and spells 104, 106, 116, 117, 120, 129, 130 to
    // the 0..6 (7-hex) loop at 0x004283A4.
    [Fact]
    public void RangedPathShowMatchesBinarySpellTargetRadiusTable()
    {
        using CombatUnitSelectionControl selection = new(EngineFixture.Engine);
        PlacedUnitHexSprite unitSprite = new(null, hexX: 5, hexY: 5) { Holder = EngineFixture.Engine, SelectedAbility = AbilityId.SpellCasting.OriginalValue };
        _ = selection.MoveSettingsList.AddChild(new MoveSettings(null) { Holder = EngineFixture.Engine, MoveObject = unitSprite });
        MemberNames.Field(typeof(MoveSelector), name: nameof(MoveSelector.CurrentMove))!.SetValue(selection, value: 0);

        HexGeometry.HexToPixel(5, 5, out int targetX, out int targetY);
        selection.RangedPath.Add(new Point3D { X = targetX, Y = targetY, Z = 0 });

        CustomImageLibrary targetImages = new(null);
        RecordingLibraryImage targetHex = new(targetImages);
        targetImages.Add(targetHex);

        CustomImageLibrary miscellaneousImages = new(null);
        RecordingLibraryImage[] miscellaneousEntries = new RecordingLibraryImage[5];
        for (int i = 0; i < miscellaneousEntries.Length; i++)
        {
            miscellaneousEntries[i] = new RecordingLibraryImage(miscellaneousImages);
            miscellaneousImages.Add(miscellaneousEntries[i]);
        }

        RangedPathHexSprite rangedPath = new(null)
        {
            Holder = EngineFixture.Engine,
            Selection = selection,
            Range = 100,
        };
        rangedPath.SetImages(targetImages, miscellaneousImages: miscellaneousImages);

        LockedSurface surface = default;
        for (int spell = 103; spell <= 130; spell++)
        {
            if (TacticalTables.SpellTypes[spell] == BattleEffectType.Breath)
            {
                continue;
            }

            targetHex.Draws.Clear();
            miscellaneousEntries[3].Draws.Clear();
            miscellaneousEntries[4].Draws.Clear();
            unitSprite.SelectedSpell = spell;

            rangedPath.Show(pixelXSurface: 0, pixelYSurface: 0, lockedSurface: surface);

            byte expectedBranch = spell is >= 104 and <= 130
                ? s_rangedPathSpellJumpTable[spell - 104]
                : TargetDefaultBranch;

            int expectedTargetDraws = expectedBranch switch
            {
                TargetRadiusTwoBranch => 19,
                TargetRadiusOneBranch => 7,
                _ => 0,
            };
            int expectedCrosshairDraws = expectedBranch == TargetDefaultBranch ? 1 : 0;

            Assert.Equal(expectedTargetDraws, targetHex.Draws.Count);
            Assert.Equal(expectedCrosshairDraws, miscellaneousEntries[3].Draws.Count + miscellaneousEntries[4].Draws.Count);
        }
    }
}
