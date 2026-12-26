// Translated from Engine.pas.
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.InteropServices;
using Aow.Engine;
using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Formats.Tree;
using Aow.Game.AI;
using Aow.Game.AI.Groups;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Combat.Actions;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Events;
using Aow.Game.Host;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Net;
using Aow.Game.Saves;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Hexes;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using Aow.Game.World.Terrain;
using Aow.Rtl;
using Aow.Rtl.Host;
using Microsoft.Extensions.Logging;
using static Aow.Rtl.DelphiPaths;
using static Aow.Rtl.DelphiStreams;
using static Aow.Rtl.DelphiStrings;

namespace Aow.Game;

// FMsgCount, FEClasses, FClassTable, FEditors, FControlNode, FComponent (the owning component),
// DebugMessage, FStartupDirectory, FOptions
public partial class GameEngine : OwningNode
{

    internal event EventHandler<DebugMessageEventArgs>? DebugMessageWritten;

    private string _startupDirectory = "";

    public EngineUsers User { get; private set; }

    /// <summary>What a host, a fixture or a test hooks into this engine.</summary>
    public EngineHooks Hooks { get; } = new();

    // AoWTC.pas CombatXLocation, CombatYLocation and CombatLLocation. The field of the strategic map for which
    // the generator of this engine built its latest battle map. The walls, houses and structures of a battle
    // map read it when they activate.
    internal MapCoordinate BattleLocation { get; set; }

    // The state Create gives the construction context of a full engine.
    private enum EngineBuild
    {
        Full,
    }

    // True for an engine that Create builds. The base constructor sets it before
    // InitializeBeforeInherited and the body below read it. Dispose reads it too, so a construction that
    // fails runs the map and game dispose work as well.
    private bool _isFullEngine;

    private protected sealed override void ReadConstructionState(object? state) => _isFullEngine = state is EngineBuild.Full;

    // Engine.pas:8814
    public override GameEngine GetEngine() => this;

    public GameEngine(CustomNode? owner) : this(null, owner: owner, playerInput: PlayerInput.Unattended) { }

    private protected GameEngine(ConstructionContext? context, CustomNode? owner) : this(context, owner: owner, playerInput: PlayerInput.Unattended) { }

    private protected GameEngine(ConstructionContext? context, CustomNode? owner, IPlayerInput playerInput) : base(context, owner)
    {
        LocalInput = playerInput ?? throw new ArgumentNullException(nameof(playerInput));
        UpdateStartupDirectory();
        Options = VerifyClasses;
        EngineClasses = [];
        ClassTable = [];
        Editors = new EngineObjectEditorList();
        ControlNode = new ControlStyleNode(this);
        ControlNode.SetControlStyle(EngineServices.Shared);
        RegisterEngineClasses([EngineClass.Of<ControlStyleObject>(), EngineClass.Of<ControlStyleNode>(), EngineClass.Of<EngineNode>(), EngineClass.Of<ResourceEditSettings>()]);
        if (!_isFullEngine)
        {
            return;
        }
        // HSEngine registered the engine level (65794) and set (66049) here. Issue 200 folded them
        // into the game classes, which the game registers below under their own ids. No file stores
        // the engine ids.
        RegisterEngineClasses([EngineClass.Of<MapContainer>(), EngineClass.Of<GameMap>()]);
        RegisterEngineClasses([EngineClass.Of<MapObjectResource>(), EngineClass.Of<MultiHexMapObjectResource>()]);
        RegisterEngineClasses([EngineClass.Of<AbstractHexagon>(), EngineClass.Of<AbstractBorderHexagon>(), EngineClass.Of<AbstractRoad>()]);
        HssFileName = "noname.hss";
        CreateHexSpriteSet();

        Options &= ~EngineModes.VerifyEObjects;
        RegisterEngineClasses([EngineClass.Of<GamePack>(), EngineClass.Of<StrategicMap>(), EngineClass.Of<MapLevel>(), EngineClass.Of<Campaign>(), EngineClass.Of<CampaignScenario>()]);
        RegisterEngineClasses([EngineClass.Of<Player>(), EngineClass.Of<Race>(), EngineClass.Of<Unit>(), EngineClass.Of<RaceResource>(), EngineClass.Of<UnitGraphicsResource>(), EngineClass.Of<UnitResource>(), EngineClass.Of<UnitHexSprite>()]);
        RegisterEngineClasses([EngineClass.Of<Hero>(), EngineClass.Of<HeroResource>(), EngineClass.Of<HeroUpgradeTokenEvent>(), EngineClass.Of<HeroJoinEventLog>(), EngineClass.Of<HeroEmergeEventLog>(), EngineClass.Of<Leader>(), EngineClass.Of<ItemGraphics>(), EngineClass.Of<Item>(), EngineClass.Of<ItemTokenEvent>(), EngineClass.Of<ItemHexSprite>(), EngineClass.Of<FaceResource>()]);
        RegisterEngineClasses([EngineClass.Of<Army>(), EngineClass.Of<ArmyHexSprite>(), EngineClass.Of<ArmyView>(), EngineClass.Of<ArmyEventLog>(), EngineClass.Of<ArmyId>(), EngineClass.Of<TurnInfoItem>()]);
        RegisterEngineClasses([EngineClass.Of<ArmyDefaultMoveTokenEvent>(), EngineClass.Of<ArmyCombatMoveTokenEvent>(), EngineClass.Of<ArmyCombineMoveTokenEvent>(), EngineClass.Of<ArmyNegotiateMoveTokenEvent>(), EngineClass.Of<NegotiateTokenEvent>(), EngineClass.Of<SaveGameTokenEvent>(), EngineClass.Of<ChangePlayerMagicTokenEvent>(), EngineClass.Of<ChangeGlobalMagicTokenEvent>()]);
        RegisterEngineClasses([EngineClass.Of<CombatLogbook>(), EngineClass.Of<CombatParty>(), EngineClass.Of<CombatData>(), EngineClass.Of<DamageCombatAction>(), EngineClass.Of<FleeCombatAction>(), EngineClass.Of<CombatUnit>()]);
        RegisterEngineClasses([EngineClass.Of<FastBattle>(), EngineClass.Of<CombatWall>(), EngineClass.Of<FastBattleUnit>(), EngineClass.Of<MoveWallCombatAction>(), EngineClass.Of<ProductionEventLog>()]);
        RegisterEngineClasses([EngineClass.Of<UpdateHeaderCombatAction>(), EngineClass.Of<NewCombatTurnCombatAction>(), EngineClass.Of<NewCombatRoundCombatAction>(), EngineClass.Of<CombatObjectTurnDoneCombatAction>()]);
        RegisterEngineClasses([EngineClass.Of<CombatEventLog>(), EngineClass.Of<CombatPlayer>(), EngineClass.Of<DiplomaticAction>(), EngineClass.Of<EmailGame>(), EngineClass.Of<RestartGameEventLog>()]);
        RegisterEngineClasses([EngineClass.Of<Structure>(), EngineClass.Of<StructureResource>(), EngineClass.Of<StructureTokenEvent>(), EngineClass.Of<ConstructStructureTokenEvent>(), EngineClass.Of<ProductionTokenEvent>(), EngineClass.Of<HeroUpdateTokenEvent>()]);
        RegisterEngineClasses([EngineClass.Of<PlayerStructure>(), EngineClass.Of<PlayerStructureResource>(), EngineClass.Of<ProductionItem>(), EngineClass.Of<UnitProduction>()]);
        RegisterEngineClasses([EngineClass.Of<Fire>(), EngineClass.Of<Fire.Resource>()]);
        RegisterEngineClasses([EngineClass.Of<NewDayEventLog>(), EngineClass.Of<ArmyInfoEventLog>(), EngineClass.Of<TextControlItem>(), EngineClass.Of<HeroUpgradeEventLog>()]);
        RegisterEngineClasses([EngineClass.Of<DiplomaticActionTokenEvent>(), EngineClass.Of<DiplomaticActionEventLog>(), EngineClass.Of<PlayerMagicEventLog>(), EngineClass.Of<DiplomaticRelationHistoryItem>(), EngineClass.Of<DiplomaticRelationHistoryList>()]);
        RegisterEngineClasses([EngineClass.Of<HuntAIGroup>(), EngineClass.Of<AIBudget>(), EngineClass.Of<AISavingsBudget>(), EngineClass.Of<AITransporterBudget>()]);
        RegisterGroupControls();
        RegisterSoundEngineClasses(this);
        RegisterNetworkEngine(this);
        RegisterMoveEvents(this);
        RegisterEventLog(this);
        RegisterAbilities(GamePack.AbilityControl);
        RegisterSpells(this);
        Editors.RegisterClass(EditorClass.Of<MapObjectEditor>());
        EmailGames.Load();
    }

    // Engine.pas:8745, then the HSEngine and AoWEngine dispose bodies when Create built the instance.
    // The failure path of Create disposes the instance, so that path runs the same body.
    public override void Dispose()
    {
        if (_isFullEngine)
        {
            CloseCampaign();
            CloseHsm(null);
            if (GamePackOrNull is not null)
            {
                UnregisterCoreSpells(this);
                UnregisterCoreAbilities(GamePack.AbilityControl);
            }

            HexSpriteMapLoaded = null;
            HexSpriteMapClosing = null;
            CloseHsm(null);
        }

        DebugMessageWritten = null;
        base.Dispose();
        EngineClasses?.Clear();
        if (_isFullEngine)
        {
            HexSpriteMapLoaded = null;
            HexSpriteMapClosing = null;
            HexSpriteSetLoaded = null;
            HexSpriteSetClosing = null;
            DictionaryOrNull?.Dispose();
            EmailGamesOrNull?.Dispose();
        }
    }

    // Engine.pas:8771
    public virtual void SetStartupDirectory(string value) => _startupDirectory = value;

    // Engine.pas:8766. A bare engine has no registry, so it keeps this body. Create has already
    // run InitializeBeforeInherited, and that path keeps the AoWEngine body.
    public virtual void UpdateStartupDirectory()
    {
        if (RegistryOrNull is null)
        {
            _startupDirectory = ExtractFilePath(LegacyApplication.Application.ExeName);
            return;
        }

        if (!IsEmpty(Registry.GetStartupDirectory()))
        {
            SetStartupDirectory(Registry.GetStartupDirectory());
        }
        else
        {
            SetStartupDirectory(ExtractFilePath(LegacyApplication.Application.ExeName));
        }

        // An empty startup directory stays empty on this path and on the bare
        // engine path above. A lone backslash names the root, not the current
        // directory, and no caller earns it from an empty name.
        if (StartupDirectory.Length > 0 && StartupDirectory[^1] != 92)
        {
            SetStartupDirectory($"{StartupDirectory}\\");
        }

        ImageLibraries.BaseImageLibraryPath = StartupDirectory;
        AudioHost.BaseSoundEnginePath = StartupDirectory;
        Dictionary.FileName = $"{StartupDirectory}Dict\\ResStr.mld";
        Dictionary.Open();
    }

    // Engine.pas:8887
    public virtual EngineObject CreateEngineObject(int classId, CustomNode? owner)
    {
        EngineClass c = GetEngineClass(classId);
        return c.CreateInstance(owner, holder: this);
    }

    // The class id selects the object. An object of another class throws, the same way the call site did.
    public T CreateEngineObject<T>(int classId, CustomNode? owner) where T : EngineObject => (T)CreateEngineObject(classId, owner: owner);

    // Engine.pas:8860
    public virtual EngineClass GetEngineClass(int classId)
    {
        return !ClassTable.TryGetValue(classId, out EngineClass? result) || result is null
            ? throw new KeyNotFoundException($"Unregistered E-ClassID found ({classId.ToString(CultureInfo.InvariantCulture)})")
            : result;
    }

    // Engine.pas:8796
    public void OutputDebugString(string S)
    {
        ILogger logger = RtlHost.LoggerFor("OpenAoW.Engine");
        if (logger.IsEnabled(LogLevel.Debug))
        {
            HostLog.DebugChannel(logger, channel: nameof(DebugChannel.User), text: S);
        }
        EngineDebugNotification.DebugInfo info = default;
        info.Channel = DebugChannel.User;
        info.Text = S;
        EventHandler<DebugMessageEventArgs>? handlers = DebugMessageWritten;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(DebugMessageWritten));
        handlers?.Invoke(this, e: new DebugMessageEventArgs(info));
    }

    // Engine.pas:8805
    public void OutputDebugMessage(DebugChannel channel, string S)
    {
        ILogger logger = RtlHost.LoggerFor("OpenAoW.Engine");
        if (logger.IsEnabled(LogLevel.Debug))
        {
            HostLog.DebugChannel(logger, channel: channel.ToString(), text: S);
        }
        EngineDebugNotification.DebugInfo info = default;
        info.Channel = channel;
        info.Text = S;
        EventHandler<DebugMessageEventArgs>? handlers = DebugMessageWritten;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(DebugMessageWritten));
        handlers?.Invoke(this, e: new DebugMessageEventArgs(info));
    }

    // Engine.pas:8835
    public void RegisterEngineClasses(ReadOnlySpan<EngineClass> classes)
    {
        for (int i = 0, last = classes.Length - 1; i <= last; i++)
        {
            if (Options.Contains(VerifyClasses))
            {
                _ = VerifyEngineObjectClass(classes[i]);
            }

            int classId = classes[i].ClassId;
            if (ClassTable.ContainsKey(classId))
            {
                throw new InvalidOperationException("EObject Class ID double defined!");
            }

            EngineClasses.Add(classes[i]);
            HashTables.Add(ClassTable, key: classes[i].ClassId, value: classes[i]);
        }
    }

    // Engine.pas:8849
    public void UnregisterEngineClasses(ReadOnlySpan<EngineClass> classes)
    {
        if (EngineClasses is null || ClassTable is null)
        {
            return;
        }

        for (int i = 0, last = classes.Length - 1; i <= last; i++)
        {
            _ = EngineClasses.Remove(classes[i]);
            int classId = classes[i].ClassId;
            _ = ClassTable.Remove(classId);
        }
    }

    // Engine.pas:8867
    public EngineObjectClassList GetDescendantClasses(Type classValue)
    {
        EngineObjectClassList l = [];
        for (int i = 0, last = EngineClasses.Count - 1; i <= last; i++)
        {
            if (classValue.IsAssignableFrom(EngineClasses[i].Type))
            {
                _ = l.Add(EngineClasses[i]);
            }
        }

        return l;
    }

    // Engine.pas:8878
    public void ActivateEngineObject(EngineObject objectValue) => IEngineAttachment.WalkAttachToEngine(objectValue, engine: this);

    // Engine.pas:8947
    // rwCreateEObject at id 0. The original backend writes the object in its engine table, inside
    // the outer table, with the class id in front. A failure of the root stores an empty table.
    public bool StoreEngineObject(Stream stream, EngineObject? objectValue, ProgressEvent? progress)
    {
        if (objectValue is null || objectValue.EngineClass.ClassId == 0)
        {
            stream.Write(GameBoundary.WritePacket(root: null, classId: 0, className: null));
            return true;
        }
        EnginePersistableFactory factory = new(this, progress: progress);
        ObjectNode root;
        try
        {
            root = TreeWriter.Write(objectValue, factory: factory);
        }
        catch (Exception)
        {
            stream.WriteByte(0);
            return true;
        }
        try
        {
            stream.Write(GameBoundary.WritePacket(root, classId: objectValue.EngineClass.ClassId, className: factory.ClassName(objectValue)));
            return true;
        }
        catch (ConversionException error) when (error.Diagnostic.Code == Codes.Unrepresentable)
        {
            FileBoundary.RecordOriginalWriteFailure("packet", profile: GameProfile.WorldMap, operation: "packet", error);
            return false;
        }
    }

    // Engine.pas:8960
    // The class id selects the class the engine table holds, and the original backend reads the
    // object. Class id 0 and an empty table return nil. A failure of the object returns nil.
    public EngineObject? RetrieveEngineObject(Stream stream, ProgressEvent? progress)
    {
        int count = checked((int)(stream.Length - stream.Position));
        byte[] image = new byte[count];
        stream.ReadExactly(image);
        int classId = GameBoundary.ReadPacketClassId(image);
        if (classId == 0)
        {
            return null;
        }

        EngineClass engineClass = GetEngineClass(classId);
        EnginePersistableFactory factory = new(this, progress: progress);
        ObjectNode root = GameBoundary.ReadPacket(image, className: engineClass.StorageKey);
        return (EngineObject?)TreeReader.ReadCreated(root, className: engineClass.StorageKey, factory: factory);
    }

    // Engine.pas:8973
    // The file goes through the game's file boundary with the caller's profile. A refused
    // preflight raises EGameFileError before an object is created (own-formats.md 4.1).
    public EngineObject? RetrieveFromFile(string fileName, ProgressEvent progress, GameProfile profile)
    {
        try
        {
            return RetrieveFromTree(FileBoundary.OpenOrRaise(fileName, profile: profile), progress: progress);
        }
        catch (ConversionException error)
        {
            throw FileBoundary.TreeFailure(fileName, profile, error);
        }
    }

    // Retrieves the object of a tree whose preflight has passed, as RetrieveEObject retrieves the
    // object of a stream: the stored class is created and loaded, and a failure gives nil. A
    // player-facing load passes a list for the objects the load goes on without (issue 384).
    public EngineObject? RetrieveFromTree(GameFileTree tree, ProgressEvent? progress, ICollection<DroppedObject>? dropped = null)
    {
        EngineObject? loaded = null;
        UseOwnSpriteOrder(tree, read: () => loaded = (EngineObject?)TreeReader.ReadCreated(tree.Root, className: tree.ClassName, factory: new EnginePersistableFactory(this, progress: progress), dropped: dropped));
        return loaded;
    }

    // The stored class is the caller's class. An object of another class throws, the same way the call site did.
    public T? RetrieveFromTree<T>(GameFileTree tree, ProgressEvent? progress, ICollection<DroppedObject>? dropped = null) where T : EngineObject => (T?)RetrieveFromTree(tree, progress: progress, dropped: dropped);

    // Loads the tree of a prepared file into an object the caller holds, as ReadEObject loads a
    // stream (persistence-tree.md 6 and 7). A failure of the object goes to the error handler as
    // rwEObject passes it to OnError. No handler continues. A player-facing load passes a list for
    // the objects the load goes on without (issue 384).
    public void ReadTree(GameFileTree tree, EngineObject objectValue, ProgressEvent? progress, bool preview = false, LoadErrorHandler? onError = null, ICollection<DroppedObject>? dropped = null)
        => UseOwnSpriteOrder(tree, read: () => TreeReader.ReadObject(tree.Root, objectValue: objectValue, factory: new EnginePersistableFactory(this, progress: progress) { OwnDocument = tree.Own }, onError: onError, preview: preview, dropped: dropped));

    // An own document already holds the live sprite order. Appending keeps a run of equal show
    // priorities. An original image still inserts before equals (deviations.md section 86).
    internal bool RestoringOwnSpriteOrder { get; private set; }

    private void UseOwnSpriteOrder(GameFileTree tree, Action read)
    {
        bool restore = RestoringOwnSpriteOrder;
        RestoringOwnSpriteOrder = tree.Own && !GateSwitches.EmulateOriginalBugs;
        try
        {
            read();
        }
        finally
        {
            RestoringOwnSpriteOrder = restore;
        }
    }

    // Engine.pas:8985
    // The tree of the object goes to the file boundary, which converts, validates and replaces the
    // file only after the whole document is serialized.
    public void StoreInFile(string fileName, EngineObject objectValue, ProgressEvent? progress, GameProfile profile) => FileBoundary.Save(fileName, profile: profile, root: objectValue, progress: progress);

    // An engine image in a memory stream at position 0, for the routines that read it.
    public static MemoryStream ImageStream(byte[] image)
    {
        MemoryStream m = new();
        m.WriteBuffer(image);
        m.Position = 0;
        return m;
    }

    // The in-scope form of WriteToFile for the hero and item lists (own-formats.md 4.1). The
    // three-argument form below stays the original byte path of the excluded PFS callers.
    public void WriteToFile(string fileName, EngineObject objectValue, ProgressEvent? progress, GameProfile profile) => FileBoundary.Save(fileName, profile: profile, root: objectValue, progress: progress);

    // The in-scope form of ReadFromFile. A refused preflight raises before Obj is read. A caller
    // that passes no list records the first dropped object. The byte-path form below stays the
    // original image path and takes no profile.
    public void ReadFromFile(string fileName, EngineObject objectValue, ProgressEvent? progress, GameProfile profile, ICollection<DroppedObject>? dropped = null)
    {
        List<DroppedObject>? owned = null;
        ICollection<DroppedObject> drops = dropped ?? (owned = []);
        try
        {
            ReadTree(FileBoundary.OpenOrRaise(fileName, profile: profile), objectValue: objectValue, progress: progress, dropped: drops);
        }
        catch (ConversionException error)
        {
            throw FileBoundary.TreeFailure(fileName, profile, error);
        }
        if (owned is { Count: > 0 })
        {
            FileBoundary.RecordDropped(fileName, profile: profile, operation: "open", dropped: owned[0]);
        }
    }

    // Engine.pas:8997
    // The original image of the object goes to the file: the tree through the original backend,
    // as WriteEObject wrote it (persistence-tree.md 13). The system hero and item libraries and
    // the e-mail game index stay original files.
    public bool WriteToFile(string fileName, EngineObject objectValue, ProgressEvent? progress)
    {
        byte[] image;
        try
        {
            image = WriteObjectImage(objectValue, progress: progress, classTable: "game");
        }
        catch (ConversionException error) when (error.Diagnostic.Code == Codes.Unrepresentable)
        {
            FileBoundary.RecordOriginalWriteFailure(fileName, profile: GameProfile.WorldMap, operation: "write", error);
            return false;
        }
        Stream f = OpenFile(fileName, mode: FileOpenMode.Create);
        try
        {
            f.Write(image);
        }
        finally
        {
            f.Dispose();
        }

        return true;
    }

    // Engine.pas:9017
    public void ReadFromFile(string fileName, EngineObject objectValue, ProgressEvent? progress)
    {
        MemoryStream m = new();
        Stream f = OpenFile(fileName, mode: FileOpenMode.Read | FileOpenMode.ShareDenyWrite);
        try
        {
            m.LoadFromStream(f);
        }
        finally
        {
            f.Dispose();
        }

        try
        {
            ReadObjectImage(m.ToArray(), objectValue: objectValue, progress: progress, classTable: "game");
        }
        finally
        {
            m.Dispose();
        }
    }

    // Engine.pas:9037
    // A game set file: the object image between two CRC words. classTable names the engine table
    // of the classes the file holds ("tactical" for the combat resources).
    public bool WriteToFileCrc(string fileName, EngineObject? objectValue, ProgressEvent? progress, string classTable = "game")
    {
        ArgumentNullException.ThrowIfNull(objectValue);
        MemoryStream m = new();
        try
        {
            try
            {
                m.Write(WriteObjectImage(objectValue, progress: progress, classTable: classTable));
            }
            catch (ConversionException error) when (error.Diagnostic.Code == Codes.Unrepresentable)
            {
                FileBoundary.RecordOriginalWriteFailure(fileName, profile: GameProfile.WorldMap, operation: "write", error);
                return false;
            }
            int crc1 = EngineServices.GetCrc32(size: (int)m.Length, buffer: m.GetBuffer());
            m.Write(Bytes.Of(ref crc1));
            int crc2 = EngineServices.GetCrc32(size: (int)m.Length, buffer: m.GetBuffer());
            Stream f = OpenFile(fileName, mode: FileOpenMode.Create);
            try
            {
                f.Write(Bytes.Of(ref crc2));
                f.Write(m.GetBuffer().AsSpan(length: (int)m.Length, start: 0));
            }
            finally
            {
                f.Dispose();
            }
        }
        finally
        {
            m.Dispose();
        }

        return true;
    }

    // Engine.pas:9061
    public bool ReadFromFileCrc(string fileName, EngineObject objectValue, ProgressEvent? progress, string classTable = "game")
    {
        MemoryStream m = new();
        Stream f = OpenFile(fileName, mode: FileOpenMode.Read | FileOpenMode.ShareDenyWrite);
        try
        {
            m.LoadFromStream(f);
            m.Position = 0;
            if (m.Length > 8)
            {
                int crc1 = MemoryMarshal.Read<int>(m.GetBuffer().AsSpan(0, length: 4));
                int size = (int)m.Length;
                int crc2 = MemoryMarshal.Read<int>(m.GetBuffer().AsSpan(size - 4, length: 4));
                int mSize = (int)m.Length;
                bool condition = crc1 == EngineServices.GetCrc32(m.GetBuffer().AsSpan(4), size: mSize - 4);
                if (condition)
                {
                    int size2 = (int)m.Length;
                    condition = crc2 == EngineServices.GetCrc32(m.GetBuffer().AsSpan(4), size: size2 - 8);
                }

                if (condition)
                {
                    ReadObjectImage(m.GetBuffer().AsSpan(length: (int)m.Length - 8, start: 4).ToArray(), objectValue: objectValue, progress: progress, classTable: classTable);
                    return true;
                }
            }
        }
        finally
        {
            f.Dispose();
            m.Dispose();
        }

        return false;
    }

    // The image TEngine.WriteEObject writes for an object (Engine.pas:8895): the tree of the object
    // through the original backend under its class, inside the outer table of id 0. classTable
    // names the engine table of the class ids of the created objects inside.
    public byte[] WriteObjectImage(EngineObject objectValue, ProgressEvent? progress, string classTable)
    {
        EnginePersistableFactory factory = new(this, progress: progress);
        return GameBoundary.WriteWrittenObject(TreeWriter.Write(objectValue, factory: factory), className: factory.ClassName(objectValue), classTable: classTable);
    }

    // Loads an object image as TEngine.ReadEObject loads it (Engine.pas:8908): the original backend
    // reads the root under the class of the object, and the tree loads into the object. A failure
    // of the object goes to the load's handler as rwEObject passes it to OnError, and no handler
    // continues.
    public void ReadObjectImage(byte[] image, EngineObject objectValue, ProgressEvent? progress, string classTable)
    {
        EnginePersistableFactory factory = new(this, progress: progress);
        TreeReader.ReadObject(GameBoundary.ReadWrittenObject(image, className: factory.ClassName(objectValue), classTable: classTable), objectValue: objectValue, factory: factory);
    }

    public List<EngineClass> EngineClasses { get; }
    public Dictionary<int, EngineClass?> ClassTable { get; }
    public EngineObjectEditorList Editors { get; }
    public ControlStyleNode ControlNode { get; }

    public string StartupDirectory { get => _startupDirectory; set => SetStartupDirectory(value); }
    public EngineModes Options { get; internal set; }

    // Engine.pas:9127
    public bool VerifyEngineObjectClass(EngineClass type)
    {
        // The native allocator byte total has no corresponding managed heap measure.
        // Exercise the same constructor and destructor without comparing GC generations.
        type.CreateInstance(null, holder: this).Dispose();
        return true;
    }

    internal const EngineModes VerifyClasses = EngineModes.VerifyEObjects;

    internal static void UnregisterSoundEngineClasses(GameEngine engine) => engine.UnregisterEngineClasses([EngineClass.Of<SfxSequence>(), EngineClass.Of<SfxLibrary>(), EngineClass.Of<Sfx>()]);

    internal static void UnregisterStorms(GameEngine engine)
    {
        SpellControl spells = engine.GamePack.SpellControl;
        spells.UnregisterSpellId(SpellId.FireStorm);
        spells.UnregisterSpellId(SpellId.DeathStorm);
        spells.UnregisterSpellId(SpellId.DivineStorm);
        spells.UnregisterSpellId(SpellId.LightningStorm);
        spells.UnregisterSpellId(SpellId.IceStorm);
        spells.UnregisterSpellId(SpellId.Pestilence);
    }

    internal static void UnregisterMountain(GameEngine engine)
    {
        engine.UnregisterEngineClasses([EngineClass.Of<MountainMapObject>(), EngineClass.Of<MountainMapObjectResource>(), EngineClass.Of<RaiseTerrainTokenEvent>(), EngineClass.Of<RaisedMountain>(), EngineClass.Of<RaisedMountain.Resource>()]);
        // { Original unregisters spell 12, although Raise Terrain registers as spell 19. }
        engine.GamePack.SpellControl.UnregisterSpellId(SpellId.PoisonPlants);
    }

    internal static void RegisterBorderHex(GameEngine engine) => engine.RegisterEngineClasses([EngineClass.Of<BorderHex>(), EngineClass.Of<BorderHex.Resource>()]);

    internal static void RegisterHex(GameEngine engine) => engine.RegisterEngineClasses([EngineClass.Of<Hex>(), EngineClass.Of<HexagonResource>()]);

    internal static void RegisterIsometricHex(GameEngine engine) => engine.RegisterEngineClasses([EngineClass.Of<IsometricHex>(), EngineClass.Of<IsometricHexResource>(), EngineClass.Of<UpperIsometricHex>(), EngineClass.Of<UpperIsometricHex.Resource>(), EngineClass.Of<LowerIsometricHex>(), EngineClass.Of<LowerIsometricHex.Resource>()]);

    internal static void RegisterRoad(GameEngine engine) => engine.RegisterEngineClasses([EngineClass.Of<Road>(), EngineClass.Of<Road.Resource>()]);

    internal static void RegisterTerrain(GameEngine engine) => engine.RegisterEngineClasses([EngineClass.Of<TerrainMapObject>(), EngineClass.Of<TerrainMapObjectResource>()]);

    [SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "Unit registration helpers share a uniform Register signature taking engine.")]
    internal static void RegisterHill(GameEngine engine)
    {
    }

    internal static void RegisterAltar(GameEngine engine) => engine.RegisterEngineClasses([EngineClass.Of<Altar>(), EngineClass.Of<AltarResource>()]);

    [SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "Unit registration helpers share a uniform Register signature taking engine.")]
    internal static void RegisterRandomNode(GameEngine engine)
    {
    }

    internal static void UnregisterHolyGround(GameEngine engine)
    {
        engine.UnregisterEngineClasses([EngineClass.Of<HolyGround>(), EngineClass.Of<HolyGround.Resource>(), EngineClass.Of<HolyGroundSpellTokenEvent>()]);
        engine.GamePack.SpellControl.UnregisterSpellId(SpellId.HolyWoods);
    }

    internal static void UnregisterOverlayObject(GameEngine engine) => engine.UnregisterEngineClasses([EngineClass.Of<OverlayObject>(), EngineClass.Of<OverlayObject.Resource>()]);

}
