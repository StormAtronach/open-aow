// Translated from AoWE.pas.
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Engine.Storage;
using Aow.Formats;
using Aow.Formats.Tree;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Combat.Actions;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Events;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Net;
using Aow.Game.Saves;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Terrain;
using Aow.Rtl;
using Aow.Rtl.Host;
using Aow.Rtl.Localize;
using static Aow.Rtl.DelphiStreams;
using static Aow.Rtl.DelphiStrings;
using static Aow.Rtl.DelphiTextCompare;

namespace Aow.Game;

// { Interface declaration run owned by P2. }
// Version, Registry, StrategicMap, GamePack, CombatMap, CombatFont, FDebugMode, AnimationDetail, Demo,
// Campaign, EmailGames, Dictionary, Language
public partial class GameEngine : OwningNode, IChildList<GameEngineChild>
{
    public new const int ClassId = 131_073;

    // The child in slot index, read as the original reads the list, without a range check.
    // AcceptsChild admits only the kinds of GameEngineChild, so the read never fails. The list has no empty slots.
    public GameEngineChild this[int index] => GameEngineChild.Of(GetChild(index)!);

    protected sealed override bool AcceptsChild(EngineObject child) => child is ControlStyleNode or World.Map.GamePack or GameMap;

    int IChildSink<GameEngineChild>.AddChild(GameEngineChild child) => AddChild(child.Node);

    public int Version { get; private set; }

    // The input the host installed for the local player. The owner-only constructor installs
    // the unattended input, and a host that takes player choices passes its own at Create.
    public IPlayerInput LocalInput { get; }

    // Create makes it before the rest of the engine. A bare engine has none until its owner sets one, for
    // which a reader asks RegistryOrNull.
    [AllowNull]
    public GameSettings Registry { get => field!; set; }
    public GameSettings? RegistryOrNull => Registry;

    // Army.PAS:5973. The world map while the engine runs one. The rules run only then, so the
    // readers read on. A reader that runs without a map (a menu, a load, a disposal) asks
    // StrategicMapOrNull.
    [AllowNull]
    public StrategicMap StrategicMap { get => field!; internal set; }
    public StrategicMap? StrategicMapOrNull => StrategicMap;

    // Army.PAS:5955. The rules pack, previously named GameSet and HexSpriteSet. Create makes it. A bare
    // engine has none, for which a reader asks GamePackOrNull.
    [AllowNull]
    public GamePack GamePack { get => field!; internal set; }
    public GamePack? GamePackOrNull => GamePack;

    // AoWTC.pas:2189 and 2222, aowTCMapEvents.pas:64. The battle map with the global's lifetime.
    // The tactical battle commands run only while the map is there, so the readers read on. A reader that
    // runs without a battle asks CombatMapOrNull.
    [AllowNull]
    public CombatMap CombatMap { get => field!; internal set; }
    public CombatMap? CombatMapOrNull => CombatMap;

    // The main form sets it before anything draws. A host that draws nothing has none.
    [AllowNull]
    public ImageLibraryFont CombatFont { get => field!; set; }
    public bool Debug { get; set; }
    public int AnimationDetail { get; private set; }
    public bool Demo { get; private set; }

    // Keepers.CAM and Storm.CAM store class id 2248704, and a save of those campaigns stores the
    // same class. The engine holds that world map campaign.
    public WorldMapCampaign? Campaign { get; private set; }

    // Create makes both before the rest of the engine. A bare engine has none, for which a reader asks the
    // OrNull form.
    [AllowNull]
    public EmailGameControl EmailGames { get => field!; private set; }
    public EmailGameControl? EmailGamesOrNull => EmailGames;
    [AllowNull]
    public IvBinaryDictionary Dictionary { get => field!; set; }
    public IvBinaryDictionary? DictionaryOrNull => Dictionary;
    public int Language { get; private set; }

    // Army.PAS:5767-5786. A bare constructor leaves the flag clear and skips this body.
    private protected sealed override void InitializeBeforeInherited(CustomNode? owner)
    {
        if (!s_fullConstruction)
        {
            return;
        }

        SetVersion(1, minor: 36, build: 53);
        Registry = new GameSettings();
        User = EngineUsers.Programmer | EngineUsers.Designer | EngineUsers.User;
        InitializeMovePoints();
        Debug = Registry.GetDebugMode();
        AnimationDetail = (byte)Registry.GetDetailLevel();
        EmailGames = new EmailGameControl(null) { Holder = this };
        Dictionary = new IvBinaryDictionary();
        Dictionary.SetDictionaryName("ResourceStringDictionary");
        // { Original selects English for every explicit language here. }
        switch (Registry.GetLanguage())
        {
            case GameSettings.Language.Auto:
                Dictionary.SetLanguage(-1);
                break;
            case GameSettings.Language.English:
                Dictionary.SetLanguage(1);
                break;
            case GameSettings.Language.German:
                Dictionary.SetLanguage(1);
                break;
            case GameSettings.Language.French:
                Dictionary.SetLanguage(1);
                break;
            case GameSettings.Language.Italian:
                Dictionary.SetLanguage(1);
                break;
            case GameSettings.Language.Spanish:
                Dictionary.SetLanguage(1);
                break;
            default:
                break;
        }

        Demo = false;
        Language = (byte)Registry.GetLanguage();
    }

    // Army.PAS:5748. A bare engine has no dictionary, so it returns the text unchanged.
    public virtual string TranslateText(string text) => DictionaryOrNull is null ? text : TranslateResourceString(text);

    // Army.PAS:5955
    public virtual void CreateHexSpriteSet()
    {
        GamePack = GamePack.Create(this, holder: this);
        GamePack.Current = GamePack;
    }

    // Army.PAS:5973. The HSEngine body assigns the map, then the game body records an AoW map.
    // The strategic copy follows this pointer for every value. A null or a combat map clears it,
    // so a failed load cannot leave the copy on a map that was disposed. Assigning the map does
    // not reset the per-game failure log. A game start and a game load do that themselves, so a
    // detached read can swap the slot and restore it without clearing the log.
    public virtual void SetHexSpriteMap(GameMap? map)
    {
        _hexSpriteMap = map;
        if (map is StrategicMap strategicMap)
        {
            StrategicMap = strategicMap;
            StrategicMap.Current = strategicMap;
        }
        else
        {
            StrategicMap = null;
            StrategicMap.Current = null;
        }
    }

    // Army.PAS:5962. The HSEngine body closes the map, then the game body clears the current map.
    public virtual void CloseHsm(ProgressEvent? progress)
    {
        try
        {
            if (_hexSpriteMap is not null)
            {
                _hexSpriteMap.SetProgressHandler(progress);
                HexSpriteMapClosing?.Invoke(this, e: new GameMapEventArgs(_hexSpriteMap));
                DisposeInstalledMap();
            }

            // A parked pointer and a live one both end here, and the strategic copy follows.
            SetHexSpriteMap(null);
        }
        catch (Exception error)
        {
            const string text = "exception occurred during CloseHSM";
            HostLog.CaughtFailure(RtlHost.Logger, error: error, text: text);
            throw new InvalidOperationException(text);
        }
    }

    // Army.PAS:5648
    public void TranslateEngineObject(EngineObject engineObject, IvDictionary dictionary)
    {
        TranslateTextStream stream = new(this)
        {
            FDictionary = dictionary
        };
        stream.Object(engineObject, id: 0);
    }

    // Army.PAS:5660
    public void TranslateEngineObjectFromFile(EngineObject engineObject, string fileName)
    {
        if (RtlHost.Files.FileExists(fileName))
        {
            IvBinaryDictionary dictionary = new();
            try
            {
                dictionary.FileName = fileName;
                dictionary.Open();
                dictionary.SetLanguage(LocalizationLanguage.Column((int)Registry.GetLanguage()));

                TranslateEngineObject(engineObject, dictionary);
                dictionary.Close();
            }
            finally
            {
                dictionary.Dispose();
            }
        }
    }

    // Army.PAS:5741
    public string TranslateResourceString(string text) => Dictionary.Language > 0 ? Dictionary.Translate(text) : CompareText(text, GameText.UndeadPluralText) == 0 ? GameText.UndeadText : text;

    // Army.PAS:5915
    public int MajorVersion => (Version >>> 24) & 0xFF;

    // Army.PAS:5918
    public int MinorVersion
    {
        get
        {
            int result = (Version >>> 16) & 0xFF;
            return result > 99 ? 99 : result;
        }
    }

    // Army.PAS:5924
    public int BuildNumber
    {
        get
        {
            int result = Version & 0xFFFF;
            return result > 9_999 ? 9_999 : result;
        }
    }

    // Army.PAS:5930
    public void SetVersion(int major, int minor, int build)
    {
        if (major < 0)
        {
            major = 0;
        }

        if (major > 99)
        {
            major = 99;
        }

        if (minor < 0)
        {
            minor = 0;
        }

        if (minor > 99)
        {
            minor = 99;
        }

        if (build < 0)
        {
            build = 0;
        }

        if (build > 9_999)
        {
            build = 9_999;
        }

        Version = (major << 24) + (minor << 16) + build;
    }

    // Army.PAS:5941
    public string GetVersionString()
    {
        string result = $"{MajorVersion.ToString(CultureInfo.InvariantCulture)}.";
        int version = MinorVersion;
        result = version < 10 ? $"{result}0{version.ToString(CultureInfo.InvariantCulture)}." : $"{result}{version.ToString(CultureInfo.InvariantCulture)}.";

        version = BuildNumber;
        if (version < 1_000)
        {
            result += "0";
        }

        if (version < 100)
        {
            result += "0";
        }

        if (version < 10)
        {
            result += "0";
        }

        return result + version.ToString(CultureInfo.InvariantCulture);
    }

    // Army.PAS:5983
    public bool RegisteredVersion()
    {
        try
        {
            MemoryStream memory = new();
            // { Original leaks Mem if opening or loading the file raises. }
            Stream fileStream = OpenFile($"{StartupDirectory}RELEASE\\GENERAL.PFS", mode: FileOpenMode.Read | FileOpenMode.ShareDenyWrite);
            try
            {
                memory.LoadFromStream(fileStream);
            }
            finally
            {
                fileStream.Dispose();
            }

            try
            {
                memory.Position = 0;
                bool isRegistered = default;
                _ = memory.Read(Bytes.Of(ref isRegistered));
                string name = "";
                StringFromStream(ref name, stream: memory);
                return isRegistered;
            }
            finally
            {
                memory.Dispose();
            }
        }
        catch
        {
            return true;
        }
    }

    // Army.PAS:6008
    public string RegisteredTo()
    {
        try
        {
            MemoryStream memory = new();
            try
            {
                memory.LoadFromFile($"{StartupDirectory}RELEASE\\GENERAL.PFS");
                bool isRegistered = default;
                _ = memory.Read(Bytes.Of(ref isRegistered));
                string name = "";
                StringFromStream(ref name, stream: memory);
                return AbilityRules.Encode(name);
            }
            finally
            {
                memory.Dispose();
            }
        }
        catch
        {
            return "";
        }
    }

    // Army.PAS:6026
    public bool RequestAccess(string name, string code)
    {
        static string RegistrationCode(string text)
        {
            string result = "";
            if (text.Length >= 4)
            {
                int checksum = 0;
                for (int i = 1; i <= text.Length; i++)
                {
                    checksum += Cp1252.Byte(text[i - 1]);
                }

                for (int i = 1; i <= 4; i++)
                {
                    string hex = unchecked((uint)((Cp1252.Byte(text[i - 1]) * checksum) + i)).ToString("X6", provider: CultureInfo.InvariantCulture);
                    result += hex[^1].ToString();
                    checksum += Cp1252.Byte(hex[^1]) + Cp1252.Byte(hex[0]);
                }
            }

            return result;
        }

        return RegisteredTo() == name && !IsEmpty(name) && code == RegistrationCode(name);
    }

    // Army.PAS:6050. Every step runs. The slot is cleared when it still holds this campaign.
    // The throw still reaches the caller.
    public void CloseCampaign()
    {
        WorldMapCampaign? campaign = Campaign;
        if (campaign is null)
        {
            return;
        }

        TeardownSequence teardown = new();
        teardown.Step("dispose campaign", step: campaign.Dispose);
        teardown.Step("clear campaign", step: () =>
        {
            if (Campaign == campaign)
            {
                Campaign = null;
            }
        });
        teardown.Finish();
    }

    // Army.PAS:6059
    // A player-facing load passes a list for the objects the load goes on without (issue 384).
    // The map is read beside the installed one. Close and install run only after that read returns a map.
    public void LoadCampaignMap(ProgressEvent? progress, ICollection<DroppedObject>? dropped = null)
    {
        if (Campaign is null || Campaign.Stream is null)
        {
            return;
        }

        List<DroppedObject>? owned = null;
        ICollection<DroppedObject> drops = dropped ?? (owned = []);
        string fileName = Campaign.FileName is { Length: > 0 } name ? name : "campaign-map";
        GameMap? map = ReadDetachedMap(Campaign.Stream, dropped: drops, fileName: fileName, progress: progress);
        if (map is null)
        {
            return;
        }

        InstallReadMap(map);
        RecordOwnedDrop(fileName, profile: GameProfile.WorldMap, operation: "open", owned: owned);
    }

    // Army.PAS:6068
    // The preflight raises before the current campaign closes (own-formats.md 2.7).
    public void LoadCampaign(string fileName, ICollection<DroppedObject>? dropped = null) => LoadCampaign(fileName, tree: FileBoundary.OpenOrRaise(fileName, profile: GameProfile.Campaign), dropped: dropped);

    // Loads a campaign file whose preflight has passed, from its tree. A null read leaves the
    // installed campaign in place.
    public void LoadCampaign(string fileName, GameFileTree tree, ICollection<DroppedObject>? dropped = null)
    {
        if (!TryReadCampaign(fileName, tree, dropped, out WorldMapCampaign? campaign))
        {
            return;
        }

        InstallReadCampaign(fileName, campaign: campaign);
    }

    // The file dialog and LoadCampaign share this read. Nothing is closed here. A null campaign
    // records the first drop, or a generic failure when the read recorded nothing.
    public bool TryReadCampaign(string fileName, GameFileTree tree, ICollection<DroppedObject>? dropped, [NotNullWhen(true)] out WorldMapCampaign? campaign)
    {
        List<DroppedObject>? owned = null;
        ICollection<DroppedObject> drops = dropped ?? (owned = []);
        FileLogRecord? previousFailure = FileBoundary.LastFailure;
        try
        {
            campaign = RetrieveFromTree<WorldMapCampaign>(tree, progress: null, dropped: drops);
        }
        catch (ConversionException error)
        {
            campaign = null;
            FileBoundary.RecordLoadFailure(fileName, profile: GameProfile.Campaign, operation: "open", error: error);
            return false;
        }
        if (campaign is null)
        {
            DroppedObject? first = FirstDropped(drops);
            if (first is not null)
            {
                FileBoundary.RecordDropped(fileName, profile: GameProfile.Campaign, operation: "open", dropped: first);
            }
            else if (ReferenceEquals(FileBoundary.LastFailure, objB: previousFailure))
            {
                FileBoundary.RecordLoadFailure(fileName, profile: GameProfile.Campaign, operation: "open", error: new InvalidDataException("The campaign was not read."));
            }

            return false;
        }

        if (owned is not null)
        {
            DroppedObject? first = FirstDropped(owned);
            if (first is not null)
            {
                FileBoundary.RecordDropped(fileName, profile: GameProfile.Campaign, operation: "open", dropped: first);
            }
        }

        // The dictionary is applied before anything closes. A bad file refuses this campaign
        // and leaves the installed one in place. The record names the dictionary.
        string dictionary = $"{StartupDirectory}Dict\\Campaign.mld";
        try
        {
            TranslateEngineObjectFromFile(campaign, fileName: dictionary);
        }
        catch (Exception error) when (error is not (OutOfMemoryException or AccessViolationException))
        {
            campaign.Dispose();
            campaign = null;
            FileBoundary.RecordLoadFailure(dictionary, profile: GameProfile.Campaign, operation: "open", error: error);
            return false;
        }

        return true;
    }

    // Assigns a campaign that was read and translated beside the installed one. The previous
    // campaign is closed here, after that read has succeeded.
    public void InstallReadCampaign(string fileName, WorldMapCampaign campaign)
    {
        CloseCampaign();
        Campaign = campaign;
        Campaign.FileName = fileName;
    }

    private static DroppedObject? FirstDropped(ICollection<DroppedObject> dropped)
    {
        foreach (DroppedObject entry in dropped)
        {
            return entry;
        }

        return null;
    }

    // Army.PAS:6076
    public void SaveCampaign(string fileName)
    {
        if (Campaign is not null)
        {
            GameMap? map = StrategicMapOrNull;
            bool isModified = map is not null && map.Status.Contains(HexSpriteMapStatuses.Modified);
            try
            {
                Campaign.Stream.Clear();
                if (StrategicMapOrNull is not null)
                {
                    SaveHsmToStream(Campaign.Stream, progress: null);
                }

                StoreInFile(fileName, Campaign, progress: null, profile: GameProfile.Campaign);
            }
            catch
            {
                map?.RestoreModified(isModified);
                throw;
            }
        }
    }

    // A postmortem stores the campaign and leaves the live stream bytes, the stream position and the
    // modified flag as they were, on success and on a throw. The map image is built in another stream.
    // With no strategic map, the file gets the bytes already in the stream.
    internal void WriteCampaignPostmortem(string fileName)
    {
        if (Campaign is null)
        {
            return;
        }

        GameMap? map = StrategicMapOrNull;
        bool isModified = map is not null && map.Status.Contains(HexSpriteMapStatuses.Modified);
        MemoryStream stream = Campaign.Stream;
        long position = stream.Position;
        byte[] live = stream.ToArray();
        try
        {
            if (map is null)
            {
                StoreInFile(fileName, objectValue: Campaign, progress: null, profile: GameProfile.Campaign);
                return;
            }

            using MemoryStream image = new();
            SaveHsmToStream(image, progress: null);
            stream.Clear();
            image.Position = 0;
            image.CopyTo(stream);
            StoreInFile(fileName, objectValue: Campaign, progress: null, profile: GameProfile.Campaign);
        }
        finally
        {
            stream.Clear();
            stream.Write(live);
            stream.Position = position;
            map?.RestoreModified(isModified);
        }
    }

    // Army.PAS:6086
    public void NewCampaign(int classId)
    {
        CloseCampaign();
        // The class id selects the world map campaign, and the factory returns that class.
        Campaign = CreateEngineObject<WorldMapCampaign>(classId, owner: null);
    }

    // intf_P2_08.inc:29. The flag is set before construction and cleared when it returns.
    public static GameEngine Create(CustomNode? owner) => Create(owner, playerInput: PlayerInput.Unattended);

    public static GameEngine Create(CustomNode? owner, IPlayerInput playerInput)
    {
        // A new engine starts the address sequence, the sound generator and the picture generator
        // of its thread, so a run gives its objects the same address stand-ins, its sounds the same
        // samples and its pictures the same draws whatever ran before it in the process (issues 417 and 457).
        ObjectAddress.Restart();
        SoundRandom.Restart();
        PresentationRandom.Restart();
        s_fullConstruction = true;
        try
        {
            return ConstructionContext.Create((owner, playerInput), static (context, arguments) => new GameEngine(context, arguments.owner, arguments.playerInput));
        }
        finally
        {
            s_fullConstruction = false;
        }
    }

    private static ReadOnlySpan<byte> MoveBits => [1, 4, 2, 8, 16, 32, 64, 128];

    private static readonly ImmutableArray<ImmutableArray<ImmutableArray<sbyte>>> s_movementTemplates = [[[-1, -1, -1, -1, -1, -1, 3, -1, -1, -1, -1, -1, -1, -1, -1, -1], [4, -1, 6, 6, 4, 3, -1, 6, 3, -1, 4, -1, 8, -1, -1, -1], [4, -1, 6, 6, 4, 3, -1, 6, 3, -1, 4, -1, 8, -1, -1, -1], [4, -1, 6, 6, 4, 3, -1, 6, 3, -1, 4, -1, 8, -1, -1, -1], [4, -1, 6, 6, 4, 3, -1, 6, 3, -1, 4, -1, 8, -1, -1, -1], [4, -1, 6, 6, 4, 3, -1, 6, 3, -1, 4, -1, 8, -1, -1, -1], [4, -1, -1, -1, -1, 3, 3, -1, 3, -1, -1, -1, 8, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, 3, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, 3, -1, -1, -1, -1, -1, -1, -1, -1, -1], [4, -1, -1, -1, 4, 3, -1, 6, 3, -1, 4, -1, 8, -1, -1, -1], [4, -1, 6, -1, 4, 3, -1, 6, 3, -1, 4, -1, 8, -1, -1, -1], [4, -1, -1, -1, -1, -1, -1, -1, 3, -1, -1, -1, 8, -1, -1, -1], [-1, -1, -1, -1, -1, -1, 3, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1]], [[4, -1, -1, -1, 4, -1, -1, 4, 4, -1, 4, -1, 8, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [4, -1, -1, -1, 4, -1, -1, 4, 4, -1, 4, -1, 8, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [4, -1, -1, -1, 4, -1, -1, 4, 4, -1, 4, -1, 8, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1]], [[4, -1, -1, -1, 4, -1, 4, 4, 4, 4, 4, -1, 4, 4, -1, -1], [4, 8, 4, 4, 4, 4, -1, 4, 4, 4, 4, -1, 4, 4, -1, -1], [4, 8, 4, 4, 4, 4, -1, 4, 4, 4, 4, -1, 4, 4, -1, -1], [4, 8, 4, 4, 4, 4, -1, 4, 4, 4, 4, -1, 4, 4, -1, -1], [4, 8, 4, 4, 4, 4, -1, 4, 4, 4, 4, -1, 4, 4, -1, -1], [4, 8, 4, 4, 4, 4, -1, 4, 4, 4, 4, -1, 4, 4, -1, -1], [4, -1, -1, -1, -1, 4, 4, -1, 4, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [4, -1, -1, -1, 4, -1, 4, 4, 4, -1, 4, -1, 4, 4, -1, -1], [4, -1, -1, -1, 4, 4, 4, 4, 4, -1, 4, -1, 4, 4, -1, -1], [4, -1, -1, -1, 4, 4, -1, 4, 4, -1, 4, -1, 4, 4, -1, -1], [4, -1, 4, -1, 4, 4, -1, 4, 4, -1, 4, -1, 4, 4, -1, -1], [4, -1, -1, -1, -1, -1, -1, -1, 4, -1, -1, -1, -1, -1, -1, -1], [4, -1, -1, -1, 4, -1, 4, 4, 4, -1, 4, -1, 4, 4, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1]], [[-1, -1, -1, -1, -1, -1, 3, -1, -1, -1, -1, -1, -1, -1, -1, -1], [4, -1, 4, 6, 4, 3, -1, 6, 3, -1, 4, -1, 8, -1, -1, -1], [4, -1, 4, 6, 4, 3, -1, 6, 3, -1, 4, -1, 8, -1, -1, -1], [4, -1, 4, 6, 4, 3, -1, 6, 3, -1, 4, -1, 8, -1, -1, -1], [4, -1, 4, 6, 4, 3, -1, 6, 3, -1, 4, -1, 8, -1, -1, -1], [4, -1, 4, 6, 4, 3, -1, 6, 3, -1, 4, -1, 8, -1, -1, -1], [4, -1, -1, -1, -1, 3, 3, -1, 3, -1, -1, -1, 8, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, 3, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, 3, -1, -1, -1, -1, -1, -1, -1, -1, -1], [4, -1, -1, -1, 4, 3, -1, 6, 3, -1, 4, -1, 8, -1, -1, -1], [4, -1, 4, -1, 4, 3, -1, 6, 3, -1, 4, -1, 8, -1, -1, -1], [4, -1, -1, -1, -1, -1, -1, -1, 3, -1, -1, -1, 8, -1, -1, -1], [-1, -1, -1, -1, -1, -1, 3, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1]], [[-1, -1, -1, -1, -1, -1, 3, -1, -1, -1, -1, -1, -1, -1, -1, -1], [4, -1, 6, 6, 4, 3, -1, 6, 3, -1, 4, -1, 8, -1, -1, -1], [4, -1, 6, 6, 4, 3, -1, 6, 3, -1, 4, -1, 8, -1, -1, -1], [4, -1, 6, 6, 4, 3, -1, 6, 3, -1, 4, -1, 8, -1, -1, -1], [4, -1, 6, 6, 4, 3, -1, 6, 3, -1, 4, -1, 8, -1, -1, -1], [4, -1, 6, 6, 4, 3, -1, 6, 3, -1, 4, -1, 8, -1, -1, -1], [4, -1, -1, -1, -1, 3, 3, -1, 3, -1, -1, -1, 8, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, 3, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, 3, -1, -1, -1, -1, -1, -1, -1, -1, -1], [4, -1, -1, -1, 4, 3, -1, 6, 3, -1, 4, -1, 8, -1, -1, -1], [3, -1, 6, -1, 3, 3, -1, 4, 3, -1, 4, -1, 8, -1, -1, -1], [4, -1, -1, -1, -1, -1, -1, -1, 3, -1, -1, -1, 8, -1, -1, -1], [-1, -1, -1, -1, -1, -1, 3, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1]], [[-1, -1, -1, -1, -1, -1, 3, -1, -1, -1, -1, -1, -1, -1, -1, -1], [4, 8, 6, 4, 4, 3, -1, 4, 3, -1, 4, -1, 8, -1, -1, -1], [4, 8, 6, 4, 4, 3, -1, 4, 3, -1, 4, -1, 8, -1, -1, -1], [4, 8, 6, 4, 4, 3, -1, 4, 3, -1, 4, -1, 8, -1, -1, -1], [4, 8, 6, 4, 4, 3, -1, 4, 3, -1, 4, -1, 8, -1, -1, -1], [4, 8, 6, 4, 4, 3, -1, 4, 3, -1, 4, -1, 8, -1, -1, -1], [4, -1, -1, -1, -1, 3, 3, -1, 3, -1, -1, -1, 8, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, 3, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, 3, -1, -1, -1, -1, -1, -1, -1, -1, -1], [4, -1, -1, -1, 4, 3, -1, 4, 3, -1, 4, -1, 8, -1, -1, -1], [4, -1, 6, -1, 4, 3, -1, 4, 3, -1, 4, -1, 8, -1, -1, -1], [4, -1, -1, -1, -1, -1, -1, -1, 3, -1, -1, -1, 8, -1, -1, -1], [-1, -1, -1, -1, -1, -1, 3, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1]], [[-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [4, -1, -1, -1, -1, -1, 3, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, 3, -1, -1, -1, -1, -1, -1, -1, -1, -1], [4, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [4, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [4, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, 3, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1]], [[-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [10, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1], [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1]]];

    private void UnregisterEnhancementAbilities(AbilityControl control)
    {
        control.UnregisterAbilityId(AbilityId.BlackBolts);
        control.UnregisterAbilityId(AbilityId.MagicBolts);
        control.UnregisterAbilityId(AbilityId.FrostBolts);
        control.UnregisterAbilityId(AbilityId.LightningBolts);
        control.UnregisterAbilityId(AbilityId.HolyBolts);
        control.UnregisterAbilityId(AbilityId.FireBreath);
        control.UnregisterAbilityId(AbilityId.ColdBreath);
        control.UnregisterAbilityId(AbilityId.BlackBreath);
        control.UnregisterAbilityId(AbilityId.DivineBreath);
        control.UnregisterAbilityId(AbilityId.GasBreath);
        control.UnregisterAbilityId(AbilityId.HurlBoulder);
        control.UnregisterAbilityId(AbilityId.HurlStones);
        control.UnregisterAbilityId(AbilityId.FlameThrowing);
        control.UnregisterAbilityId(AbilityId.CallFlames);
        control.UnregisterAbilityId(AbilityId.FireCannon);
        control.UnregisterAbilityId(AbilityId.FireMusket);
        control.UnregisterAbilityId(AbilityId.DoomGaze);
        control.UnregisterAbilityId(AbilityId.ShootJavelin);
        control.UnregisterAbilityId(AbilityId.ShootBlackJavelin);
        control.UnregisterAbilityId(AbilityId.PoisonDarts);
        control.UnregisterAbilityId(AbilityId.VenomousSpit);
    }

    private void UnregisterTouchAbilities(AbilityControl control)
    {
        control.UnregisterAbilityId(AbilityId.Strike);
        control.UnregisterAbilityId(AbilityId.LifeStealing);
        control.UnregisterAbilityId(AbilityId.Charge);
        control.UnregisterAbilityId(AbilityId.DragonSlaying);
        control.UnregisterAbilityId(AbilityId.Parry);
        control.UnregisterAbilityId(AbilityId.ExtraStrike);
        control.UnregisterAbilityId(AbilityId.FirstStrike);
        control.UnregisterAbilityId(AbilityId.EntangleStrike);
        control.UnregisterAbilityId(AbilityId.FireStrike);
        control.UnregisterAbilityId(AbilityId.ColdStrike);
        control.UnregisterAbilityId(AbilityId.LightningStrike);
        control.UnregisterAbilityId(AbilityId.PoisonStrike);
        control.UnregisterAbilityId(AbilityId.DeathStrike);
        control.UnregisterAbilityId(AbilityId.HolyStrike);
        control.UnregisterAbilityId(AbilityId.MagicStrike);
    }

    private static void UnregisterCoreSpells(GameEngine engine)
    {
        SpellControl? control = engine.GamePackOrNull?.SpellControl;
        engine.UnregisterEngineClasses([EngineClass.Of<SpellTokenEvent>()]);
        engine.UnregisterEngineClasses([EngineClass.Of<SpellCastEventLog>()]);
        engine.UnregisterEngineClasses([EngineClass.Of<UnitSpellTokenEvent>(), EngineClass.Of<UnitSpellCombatAction>()]);
        control?.UnregisterAll();
    }

    private void UnregisterCoreAbilities(AbilityControl control)
    {
        UnregisterEngineClasses([EngineClass.Of<CosmagicSurgeryEnchantment>(), EngineClass.Of<LeadershipAbilityData>()]);
        UnregisterEngineClasses([EngineClass.Of<DurationAbilityData>(), EngineClass.Of<MultiLevelAbilityData>(), EngineClass.Of<RangedAttackCombatAction>(), EngineClass.Of<SelfDestructCombatAction>(), EngineClass.Of<StrikeCombatAction>(), EngineClass.Of<DispelMagicAbilityCombatAction>()]);
        UnregisterEngineClasses([EngineClass.Of<UnitEnchantmentAbilityData>(), EngineClass.Of<UnitEnchantment>(), EngineClass.Of<DispelMagicAbilityTokenEvent>()]);
        UnregisterEngineClasses([EngineClass.Of<CommandCombatAction>(), EngineClass.Of<CommandedAbilityData>(), EngineClass.Of<CommandAbilityData>(), EngineClass.Of<HealingTokenEvent>(), EngineClass.Of<DispelMagicAbilityData>()]);
        UnregisterEngineClasses([EngineClass.Of<PossessCombatAction>(), EngineClass.Of<WebCombatAction>(), EngineClass.Of<HealingCombatAction>(), EngineClass.Of<EntangleCombatAction>(), EngineClass.Of<HealingAbilityData>(), EngineClass.Of<InvokeDeathCombatAction>()]);
        control.UnregisterAbilityId(AbilityId.FireBreath);
        control.UnregisterAbilityId(AbilityId.ColdBreath);
        control.UnregisterAbilityId(AbilityId.BlackBreath);
        control.UnregisterAbilityId(AbilityId.DivineBreath);
        control.UnregisterAbilityId(AbilityId.GasBreath);
        control.UnregisterAbilityId(AbilityId.RoundAttack);
        control.UnregisterAbilityId(AbilityId.Entangle);
        control.UnregisterAbilityId(AbilityId.Web);
        control.UnregisterAbilityId(AbilityId.SelfDestruct);
        control.UnregisterAbilityId(AbilityId.Charm);
        control.UnregisterAbilityId(AbilityId.Charmed);
        control.UnregisterAbilityId(AbilityId.Dominate);
        control.UnregisterAbilityId(AbilityId.Dominated);
        control.UnregisterAbilityId(AbilityId.Seduce);
        control.UnregisterAbilityId(AbilityId.Seduced);
        control.UnregisterAbilityId(AbilityId.Archery);
        control.UnregisterAbilityId(AbilityId.Healing);
        control.UnregisterAbilityId(AbilityId.Leadership);
        control.UnregisterAbilityId(AbilityId.SpellCasting);
        control.UnregisterAbilityId(AbilityId.TurnUndead);
        control.UnregisterAbilityId(AbilityId.InvokeDeath);
        control.UnregisterAbilityId(AbilityId.HolyChampion);
        control.UnregisterAbilityId(AbilityId.UnholyChampion);
        control.UnregisterAbilityId(AbilityId.Construct);
        control.UnregisterAbilityId(AbilityId.DispelMagic);
        control.UnregisterAbilityId(AbilityId.WallCrushing);
        control.UnregisterAbilityId(AbilityId.Transport);
        control.UnregisterAbilityId(AbilityId.Possess);
        control.UnregisterAbilityId(AbilityId.Possessed);
        UnregisterEnhancementAbilities(control);
        UnregisterTouchAbilities(control);
    }

    private static readonly string s_registerLifeStealingText = "Life Stealing";

    private static readonly string s_registerChargeText = "Charge";

    private static readonly string s_registerDragonSlayingText = "Dragon Slaying";

    private static readonly string s_registerParryText = "Parry";

    private static readonly string s_registerExtraStrikeText = "Extra Strike";

    private static readonly string s_registerFirstStrikeText = "First Strike";

    private static readonly string s_registerEntangleStrikeText = "Entangle Strike";

    private static readonly string s_registerFireStrikeText = "Fire Strike";

    private static readonly string s_registerColdStrikeText = "Cold Strike";

    private static readonly string s_registerLightningStrikeText = "Lightning Strike";

    private static readonly string s_registerPoisonStrikeText = "Poison Strike";

    private static readonly string s_registerDeathStrikeText = "Death Strike";

    private static readonly string s_registerHolyStrikeText = "Holy Strike";

    private static readonly string s_registerMagicStrikeText = "Magic Strike";

    private static readonly string s_registerBlackBoltsText = "Black Bolts";

    private static readonly string s_registerMagicBoltsText = "Magic Bolts";

    private static readonly string s_registerFrostBoltsText = "Frost Bolts";

    private static readonly string s_registerLightningBoltsText = "Lightning Bolts";

    private static readonly string s_registerHolyBoltsText = "Holy Bolts";

    private static readonly string s_registerBlackBreathText = "Black Breath";

    private static readonly string s_registerDivineBreathText = "Divine Breath";

    private static readonly string s_registerGasBreathText = "Gas Breath";

    private static readonly string s_registerShootJavelinText = "Shoot Javelin";

    private static readonly string s_registerShootBlackJavelinText = "Shoot Black Javelin";

    private static readonly string s_registerHurlStonesText = "Hurl Stones";

    private static readonly string s_registerFireMusketText = "Fire Musket";

    private static readonly string s_registerFireCannonText = "Fire Cannon";

    private static readonly string s_registerHurlBoulderText = "Hurl Boulder";

    private static readonly string s_registerVenomousSpitText = "Venomous Spit";

    private static readonly string s_registerArcheryText = "Archery";

    private static readonly string s_registerPoisonDartsText = "Poison Darts";

    private static readonly string s_registerDoomGazeText = "Doom Gaze";

    [SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "The Delphi signature keeps enchantment and the original ignores it.")]
    private RangedAttackAbility CreateRangedAttack(AbilityId id, string name, int attack, int damage, int repeats, RangedAttackAbility.CombatRange range, DamageTypes damageTypes, int enchantment)
    {
        RangedAttackAbility ability = new(null, holder: this, abilityId: id)
        {
            AbilityName = name,
            RangeRangedAttack = range,
            DamageTypesRangedAttack = damageTypes,
            AttackRangedAttack = attack,
            DamageRangedAttack = damage,
            AttackRepeatRangedAttack = repeats
        };
        // { Original ignores Enchantment. }
        return ability;
    }

    [SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "The Delphi signature keeps enchantment and the original ignores it.")]
    private BoltsAbility CreateBolts(AbilityId id, string name, int attack, int damage, DamageType damageType, int enchantment)
    {
        BoltsAbility ability = new(null, holder: this, abilityId: id)
        {
            AbilityName = name,
            DamageTypesRangedAttack = damageType.ToFlag(),
            DamageRangedAttack = damage,
            AttackRangedAttack = attack.TruncateToSByte()
        };
        // { Original ignores Enchantment. }
        return ability;
    }

    [SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "The Delphi signature keeps enchantment and the original ignores it.")]
    private BreathAbility CreateBreath(AbilityId id, string name, DamageType damageType, int enchantment)
    {
        BreathAbility ability = new(null, holder: this, abilityId: id)
        {
            AbilityName = name,
            DamageTypesRangedAttack = damageType.ToFlag()
        };
        // { Original ignores Enchantment. }
        return ability;
    }

    private StrikeEnhancementAbility CreateStrikeEnhancement(AbilityId id, string name, AbilitySelectionTypes selection)
    {
        StrikeEnhancementAbility ability = new(null, holder: this, abilityId: id)
        {
            SelectionTypes = selection,
            AbilityName = name
        };
        return ability;
    }

    private void RegisterRangedGroup1(AbilityControl control)
    {
        control.RegisterAbility(CreateBolts(AbilityId.BlackBolts, name: TranslateResourceString(s_registerBlackBoltsText), attack: 6, damage: 3, damageType: DamageType.Death, enchantment: 126));
        control.RegisterAbility(CreateBolts(AbilityId.MagicBolts, name: TranslateResourceString(s_registerMagicBoltsText), attack: 7, damage: 3, damageType: DamageType.Magic, enchantment: 124));
        control.RegisterAbility(CreateBolts(AbilityId.FrostBolts, name: TranslateResourceString(s_registerFrostBoltsText), attack: 6, damage: 3, damageType: DamageType.Cold, enchantment: 125));
        control.RegisterAbility(CreateBolts(AbilityId.LightningBolts, name: TranslateResourceString(s_registerLightningBoltsText), attack: 6, damage: 3, damageType: DamageType.Lightning, enchantment: -1));
        control.RegisterAbility(CreateBolts(AbilityId.HolyBolts, name: TranslateResourceString(s_registerHolyBoltsText), attack: 6, damage: 3, damageType: DamageType.Holy, enchantment: 125));
        control.RegisterAbility(CreateBreath(AbilityId.FireBreath, name: TranslateResourceString(GameText.FireBreathText), damageType: DamageType.Fire, enchantment: -1));
        control.RegisterAbility(CreateBreath(AbilityId.ColdBreath, name: TranslateResourceString(GameText.ColdBreathText), damageType: DamageType.Cold, enchantment: -1));
    }

    private void RegisterRangedGroup2(AbilityControl control)
    {
        control.RegisterAbility(CreateBreath(AbilityId.BlackBreath, name: TranslateResourceString(s_registerBlackBreathText), damageType: DamageType.Death, enchantment: -1));
        control.RegisterAbility(CreateBreath(AbilityId.DivineBreath, name: TranslateResourceString(s_registerDivineBreathText), damageType: DamageType.Holy, enchantment: -1));
        control.RegisterAbility(CreateBreath(AbilityId.GasBreath, name: TranslateResourceString(s_registerGasBreathText), damageType: DamageType.Poison, enchantment: -1));
        control.RegisterAbility(new FlameThrowingAbility(null, holder: this));
        control.RegisterAbility(CreateRangedAttack(AbilityId.ShootJavelin, name: TranslateResourceString(s_registerShootJavelinText), attack: 5, damage: 5, repeats: 2, range: RangedAttackAbility.CombatRange.Long, damageTypes: DamageTypes.Physical, enchantment: 122));
        control.RegisterAbility(CreateRangedAttack(AbilityId.ShootBlackJavelin, name: TranslateResourceString(s_registerShootBlackJavelinText), attack: 5, damage: 5, repeats: 2, range: RangedAttackAbility.CombatRange.Long, damageTypes: DamageTypes.Death | DamageTypes.Physical, enchantment: 123));
        control.RegisterAbility(CreateRangedAttack(AbilityId.HurlStones, name: TranslateResourceString(s_registerHurlStonesText), attack: 3, damage: 1, repeats: 4, range: RangedAttackAbility.CombatRange.Medium, damageTypes: DamageTypes.Physical, enchantment: 111));
    }

    private void RegisterRangedGroup3(AbilityControl control)
    {
        control.RegisterAbility(CreateRangedAttack(AbilityId.FireMusket, name: TranslateResourceString(s_registerFireMusketText), attack: 5, damage: 7, repeats: 1, range: RangedAttackAbility.CombatRange.Long, damageTypes: DamageTypes.Physical, enchantment: 113));
        control.RegisterAbility(CreateRangedAttack(AbilityId.FireCannon, name: TranslateResourceString(s_registerFireCannonText), attack: 5, damage: 8, repeats: 1, range: RangedAttackAbility.CombatRange.Long, damageTypes: DamageTypes.Physical | DamageTypes.Wall, enchantment: 112));
        control.RegisterAbility(CreateRangedAttack(AbilityId.HurlBoulder, name: TranslateResourceString(s_registerHurlBoulderText), attack: 3, damage: 7, repeats: 1, range: RangedAttackAbility.CombatRange.Long, damageTypes: DamageTypes.Physical | DamageTypes.Wall, enchantment: 110));
        control.RegisterAbility(CreateRangedAttack(AbilityId.VenomousSpit, name: TranslateResourceString(s_registerVenomousSpitText), attack: 5, damage: 4, repeats: 1, range: RangedAttackAbility.CombatRange.Short, damageTypes: DamageTypes.Poison, enchantment: -1));
        control.RegisterAbility(CreateRangedAttack(AbilityId.CallFlames, name: TranslateResourceString(GameText.CallFlamesText), attack: 5, damage: 4, repeats: 1, range: RangedAttackAbility.CombatRange.Medium, damageTypes: DamageTypes.Fire, enchantment: -1));
        control.RegisterAbility(CreateRangedAttack(AbilityId.Archery, name: TranslateResourceString(s_registerArcheryText), attack: 4, damage: 2, repeats: 2, range: RangedAttackAbility.CombatRange.Medium, damageTypes: DamageTypes.Physical, enchantment: -1));
    }

    private void RegisterRangedGroup4(AbilityControl control)
    {
        control.RegisterAbility(CreateRangedAttack(AbilityId.PoisonDarts, name: TranslateResourceString(s_registerPoisonDartsText), attack: 4, damage: 1, repeats: 3, range: RangedAttackAbility.CombatRange.Medium, damageTypes: DamageTypes.Poison | DamageTypes.Physical, enchantment: 114));
        control.RegisterAbility(CreateRangedAttack(AbilityId.DoomGaze, name: TranslateResourceString(s_registerDoomGazeText), attack: 6, damage: 5, repeats: 1, range: RangedAttackAbility.CombatRange.Long, damageTypes: DamageTypes.Death, enchantment: -1));
    }

    private void RegisterStrikeGroup1(AbilityControl control)
    {
        control.RegisterAbility(new StrikeAbility(null, holder: this));
        control.RegisterAbility(CreateStrikeEnhancement(AbilityId.LifeStealing, name: TranslateResourceString(s_registerLifeStealingText), selection: AbilitySelectionTypes.Unit | AbilitySelectionTypes.AttackItem | AbilitySelectionTypes.Editor));
        control.RegisterAbility(CreateStrikeEnhancement(AbilityId.Charge, name: TranslateResourceString(s_registerChargeText), selection: AbilitySelectionTypes.Unit | AbilitySelectionTypes.Editor));
        control.RegisterAbility(CreateStrikeEnhancement(AbilityId.DragonSlaying, name: TranslateResourceString(s_registerDragonSlayingText), selection: AbilitySelectionTypes.Unit | AbilitySelectionTypes.AttackItem | AbilitySelectionTypes.Editor));
        control.RegisterAbility(CreateStrikeEnhancement(AbilityId.Parry, name: TranslateResourceString(s_registerParryText), selection: AbilitySelectionTypes.Unit | AbilitySelectionTypes.Editor));
        control.RegisterAbility(CreateStrikeEnhancement(AbilityId.ExtraStrike, name: TranslateResourceString(s_registerExtraStrikeText), selection: AbilitySelectionTypes.Unit | AbilitySelectionTypes.AttackItem | AbilitySelectionTypes.Editor));
        control.RegisterAbility(CreateStrikeEnhancement(AbilityId.FirstStrike, name: TranslateResourceString(s_registerFirstStrikeText), selection: AbilitySelectionTypes.Unit | AbilitySelectionTypes.AttackItem | AbilitySelectionTypes.Editor));
    }

    private void RegisterStrikeGroup2(AbilityControl control)
    {
        control.RegisterAbility(CreateStrikeEnhancement(AbilityId.EntangleStrike, name: TranslateResourceString(s_registerEntangleStrikeText), selection: AbilitySelectionTypes.Unit));
        control.RegisterAbility(CreateStrikeEnhancement(AbilityId.FireStrike, name: TranslateResourceString(s_registerFireStrikeText), selection: AbilitySelectionTypes.Unit | AbilitySelectionTypes.AttackItem));
        control.RegisterAbility(CreateStrikeEnhancement(AbilityId.ColdStrike, name: TranslateResourceString(s_registerColdStrikeText), selection: AbilitySelectionTypes.Unit | AbilitySelectionTypes.AttackItem));
        control.RegisterAbility(CreateStrikeEnhancement(AbilityId.LightningStrike, name: TranslateResourceString(s_registerLightningStrikeText), selection: AbilitySelectionTypes.Unit | AbilitySelectionTypes.AttackItem));
        control.RegisterAbility(CreateStrikeEnhancement(AbilityId.PoisonStrike, name: TranslateResourceString(s_registerPoisonStrikeText), selection: AbilitySelectionTypes.Unit | AbilitySelectionTypes.AttackItem));
        control.RegisterAbility(CreateStrikeEnhancement(AbilityId.DeathStrike, name: TranslateResourceString(s_registerDeathStrikeText), selection: AbilitySelectionTypes.Unit | AbilitySelectionTypes.AttackItem));
    }

    private void RegisterStrikeGroup3(AbilityControl control)
    {
        control.RegisterAbility(CreateStrikeEnhancement(AbilityId.HolyStrike, name: TranslateResourceString(s_registerHolyStrikeText), selection: AbilitySelectionTypes.Unit | AbilitySelectionTypes.AttackItem));
        control.RegisterAbility(CreateStrikeEnhancement(AbilityId.MagicStrike, name: TranslateResourceString(s_registerMagicStrikeText), selection: AbilitySelectionTypes.Unit | AbilitySelectionTypes.AttackItem));
    }

    private void RegisterEnhancements(AbilityControl control)
    {
        RegisterRangedGroup1(control);
        RegisterRangedGroup2(control);
        RegisterRangedGroup3(control);
        // Original ranged-attack registration
        RegisterRangedGroup4(control);
    }

    private void RegisterTouches(AbilityControl control)
    {
        RegisterStrikeGroup1(control);
        RegisterStrikeGroup2(control);
        // Original strike registration
        RegisterStrikeGroup3(control);
    }

    internal static void InitializeMovePoints()
    {
        foreach (ref MovePointTable table in MovementTables.MovePointTables.AsSpan())
        {
            table.Fill(-1);
        }

        for (int mask = 0; mask <= 255; mask++)
        {
            for (int overlay = -1; overlay <= 11; overlay++)
            {
                for (int terrainNumber = 0; terrainNumber <= 15; terrainNumber++)
                {
                    int points = 127;
                    int templateTerrain = TemplateTerrain(terrainNumber, overlay);
                    for (int moveType = 0; moveType <= 7; moveType++)
                    {
                        int templatePoints = s_movementTemplates[moveType][templateTerrain][overlay - MovementTables.FirstOverlay];
                        if ((mask & MoveBits[moveType]) != 0 && templatePoints != -1 && templatePoints < points)
                        {
                            points = templatePoints;
                        }
                    }

                    if (points != 127)
                    {
                        MovementTables.MovePointTables[mask][terrainNumber][overlay - MovementTables.FirstOverlay] = (sbyte)points;
                    }
                }
            }
        }
    }

    // The template of the original closes underground ice with a road or a bridge to every move type, and the
    // game ships a bridge for that ice. The two overlays take the costs of surface ice (deviations.md
    // section 145).
    private static int TemplateTerrain(int terrain, int overlay)
        => !GateSwitches.EmulateOriginalBugs
            && terrain == TerrainType.UndergroundIce.ToOriginal()
            && overlay is (int)OverlayType.Road or (int)OverlayType.Bridge
                ? TerrainType.Ice.ToOriginal()
                : terrain;

    private static void RegisterGroupControls()
    {
    }

    private static void RegisterMoveEvents(GameEngine engine) => engine.RegisterEngineClasses([EngineClass.Of<EndTurnTokenEvent>(), EngineClass.Of<GameOverTokenEvent>(), EngineClass.Of<MultiMoveTokenEvent>(), EngineClass.Of<CheatTokenEvent>(), EngineClass.Of<DisbandUnitTokenEvent>(), EngineClass.Of<ChangePlayerSettingsTokenEvent>(), EngineClass.Of<CombatFlowControlTokenEvent>(), EngineClass.Of<TerminatePlayerTokenEvent>()]);

    private void RegisterAbilities(AbilityControl control)
    {
        RegisterEngineClasses([EngineClass.Of<CosmagicSurgeryEnchantment>(), EngineClass.Of<LeadershipAbilityData>(), EngineClass.Of<DispelMagicAbilityCombatAction>()]);
        RegisterEngineClasses([EngineClass.Of<DurationAbilityData>(), EngineClass.Of<MultiLevelAbilityData>(), EngineClass.Of<RangedAttackCombatAction>(), EngineClass.Of<SelfDestructCombatAction>(), EngineClass.Of<StrikeCombatAction>()]);
        RegisterEngineClasses([EngineClass.Of<UnitEnchantmentAbilityData>(), EngineClass.Of<UnitEnchantment>(), EngineClass.Of<DispelMagicAbilityTokenEvent>(), EngineClass.Of<PossessedAbilityData>()]);
        RegisterEngineClasses([EngineClass.Of<CommandCombatAction>(), EngineClass.Of<CommandedAbilityData>(), EngineClass.Of<CommandAbilityData>(), EngineClass.Of<HealingTokenEvent>(), EngineClass.Of<DispelMagicAbilityData>()]);
        RegisterEngineClasses([EngineClass.Of<PossessCombatAction>(), EngineClass.Of<WebCombatAction>(), EngineClass.Of<HealingCombatAction>(), EngineClass.Of<EntangleCombatAction>(), EngineClass.Of<HealingAbilityData>(), EngineClass.Of<TurnUndeadCombatAction>(), EngineClass.Of<InvokeDeathCombatAction>()]);
        control.RegisterAbility(new LeadershipAbility(null, holder: this));
        control.RegisterAbility(new EntangleAbility(null, holder: this));
        control.RegisterAbility(new WebAbility(null, holder: this));
        control.RegisterAbility(new SelfDestructAbility(null, holder: this));
        control.RegisterAbility(new RoundAttackAbility(null, holder: this));
        control.RegisterAbility(new CharmAbility(null, holder: this));
        control.RegisterAbility(new CharmedAbility(null, holder: this));
        control.RegisterAbility(new DominateAbility(null, holder: this));
        control.RegisterAbility(new DominatedAbility(null, holder: this));
        control.RegisterAbility(new SeduceAbility(null, holder: this));
        control.RegisterAbility(new SeducedAbility(null, holder: this));
        control.RegisterAbility(new HealingAbility(null, holder: this));
        control.RegisterAbility(new SpellCastingAbility(null, holder: this));
        control.RegisterAbility(new TurnUndeadAbility(null, holder: this));
        control.RegisterAbility(new InvokeDeathAbility(null, holder: this));
        control.RegisterAbility(new ConstructAbility(null, holder: this));
        control.RegisterAbility(new DispelMagicAbility(null, holder: this));
        control.RegisterAbility(new WallCrushingAbility(null, holder: this));
        control.RegisterAbility(new TransportAbility(null, holder: this));
        control.RegisterAbility(new PossessAbility(null, holder: this));
        control.RegisterAbility(new PossessedAbility(null, holder: this));
        RegisterEnhancements(control);
        RegisterTouches(control);
    }

    private static void RegisterSpells(GameEngine engine)
    {
        engine.RegisterEngineClasses([EngineClass.Of<SpellTokenEvent>()]);
        engine.RegisterEngineClasses([EngineClass.Of<SpellCastEventLog>()]);
        engine.RegisterEngineClasses([EngineClass.Of<UnitSpellTokenEvent>(), EngineClass.Of<UnitSpellCombatAction>()]);
    }

    internal static void StringFromStream(ref string text, Stream stream)
    {
        int length = default;
        stream.ReadExactly(Bytes.Of(ref length));
        if (length < 0)
        {
            throw new ArgumentOutOfRangeException(paramName: null, message: "Negative string length");
        }

        byte[] buffer = new byte[length];
        Cp1252.Encode(text)[..Math.Min(text.Length, length)].CopyTo(buffer);
        // A failed read leaves the resized value in the destination.
        text = Cp1252.Decode(buffer);
        int transferred = stream.Read(buffer);
        if (transferred != buffer.Length)
        {
            text = Cp1252.Decode(buffer);
            return;
        }

        text = Cp1252.Decode(buffer);
    }

    private static void RegisterEventLog(GameEngine engine) => engine.RegisterEngineClasses([EngineClass.Of<TextEventLog>(), EngineClass.Of<EndTurnEventLog>(), EngineClass.Of<GameOverEventLog>(), EngineClass.Of<LocationTextEventLog>()]);

    private static void RegisterNetworkEngine(GameEngine engine) => engine.RegisterEngineClasses([EngineClass.Of<TokenPackage>(), EngineClass.Of<PassTokenTokenEvent>(), EngineClass.Of<SyncTokenEvent>()]);

    private static void RegisterSoundEngineClasses(GameEngine engine) => engine.RegisterEngineClasses([EngineClass.Of<SfxSequence>(), EngineClass.Of<SfxLibrary>(), EngineClass.Of<Sfx>()]);

    internal static void UnregisterCitySpells(GameEngine engine)
    {
        engine.UnregisterEngineClasses([EngineClass.Of<CityEnchantmentSpellTokenEvent>(), EngineClass.Of<CityTargetSpellTokenEvent>(), EngineClass.Of<TownGateTokenEvent>()]);
        SpellControl spellControl = engine.GamePack.SpellControl;
        spellControl.UnregisterSpellId(SpellId.Anarchy);
        // { Original leaves Town Quake ($47) registered. }
        spellControl.UnregisterSpellId(SpellId.TownGate);
        spellControl.UnregisterSpellId(SpellId.FountainOfLife);
        spellControl.UnregisterSpellId(SpellId.GoldRush);
        spellControl.UnregisterSpellId(SpellId.AntiMagicShell);
        spellControl.UnregisterSpellId(SpellId.Warmonger);
        spellControl.UnregisterSpellId(SpellId.AnimateRuins);
    }

    internal static void UnregisterCombatSpells(GameEngine engine)
    {
        SpellControl control = engine.GamePack.SpellControl;
        engine.UnregisterEngineClasses([EngineClass.Of<CombatSpellCombatAction>(), EngineClass.Of<FastBattleTerrorCombatAction>(), EngineClass.Of<TacticalBattleTerrorCombatAction>(), EngineClass.Of<RecallSpiritCombatAction>(), EngineClass.Of<AnimateDeadCombatAction>(), EngineClass.Of<FastBattleHighPrayerCombatAction>(), EngineClass.Of<TacticalBattleHighPrayerCombatAction>(), EngineClass.Of<EntangleSpellCombatAction>(), EngineClass.Of<MindDecayCombatAction>(), EngineClass.Of<TurnUndeadSpellCombatAction>(), EngineClass.Of<SlowCombatAction>()]);
        control.UnregisterSpellId(SpellId.SolarFlare);
        control.UnregisterSpellId(SpellId.TurnUndead);
        control.UnregisterSpellId(SpellId.HighPrayer);
        control.UnregisterSpellId(SpellId.DeathRay);
        control.UnregisterSpellId(SpellId.DiseaseCloud);
        control.UnregisterSpellId(SpellId.Terror);
        control.UnregisterSpellId(SpellId.MindDecay);
        control.UnregisterSpellId(SpellId.ChainLightning);
        control.UnregisterSpellId(SpellId.ColdBreath);
        control.UnregisterSpellId(SpellId.Slow);
        control.UnregisterSpellId(SpellId.Entangle);
        control.UnregisterSpellId(SpellId.Tremors);
        control.UnregisterSpellId(SpellId.CallFlames);
        control.UnregisterSpellId(SpellId.FireBreath);
        control.UnregisterSpellId(SpellId.Swarm);
        control.UnregisterSpellId(SpellId.GreatHail);
        control.UnregisterSpellId(SpellId.Fireball);
        control.UnregisterSpellId(SpellId.Geyser);
        control.UnregisterSpellId(SpellId.IceShards);
        control.UnregisterSpellId(SpellId.FrostBeam);
        control.UnregisterSpellId(SpellId.Vaporize);
        control.UnregisterSpellId(SpellId.Stoning);
        control.UnregisterSpellId(SpellId.FlamingArrow);
        control.UnregisterSpellId(SpellId.Ooze);
        control.UnregisterSpellId(SpellId.SacredWrath);
        control.UnregisterSpellId(SpellId.AnimateDead);
        control.UnregisterSpellId(SpellId.RecallSpirits);
        control.UnregisterSpellId(SpellId.WindsOfFury);
        control.UnregisterSpellId(SpellId.ShockWave);
        control.UnregisterSpellId(SpellId.SacrificialFlame);
    }

    internal static void UnregisterGlobalSpells(GameEngine engine)
    {
        SpellControl control = engine.GamePack.SpellControl;
        engine.UnregisterEngineClasses([EngineClass.Of<WarpPartyTokenEvent>(), EngineClass.Of<DisjunctionTokenEvent>()]);
        control.UnregisterSpellId(SpellId.ConcealArea);
        control.UnregisterSpellId(SpellId.BirdsView);
        control.UnregisterSpellId(SpellId.WarpParty);
        control.UnregisterSpellId(SpellId.Disjunction);
        control.UnregisterSpellId(SpellId.ResurrectHero);
        control.UnregisterSpellId(SpellId.AnimateHero);
        control.UnregisterSpellId(SpellId.CallHero);
        control.UnregisterSpellId(SpellId.Crusade);
    }

    internal static void UnregisterGlobalEnchantmentSpells(GameEngine engine)
    {
        SpellControl control = engine.GamePack.SpellControl;
        control.UnregisterSpellId(SpellId.EnchantedRoads);
        control.UnregisterSpellId(SpellId.Hatred);
        control.UnregisterSpellId(SpellId.Harmony);
        control.UnregisterSpellId(SpellId.PowerLeak);
        control.UnregisterSpellId(SpellId.Flood);
        control.UnregisterSpellId(SpellId.AirMastery);
        control.UnregisterSpellId(SpellId.LifeMastery);
        control.UnregisterSpellId(SpellId.DeathMastery);
        control.UnregisterSpellId(SpellId.FireMastery);
        control.UnregisterSpellId(SpellId.EarthMastery);
        control.UnregisterSpellId(SpellId.WaterMastery);
        control.UnregisterSpellId(SpellId.SpellWard);
        engine.UnregisterEngineClasses([EngineClass.Of<EnchantedRoadsEnchantment>(), EngineClass.Of<GlobalEnchantmentSpellTokenEvent>(), EngineClass.Of<GlobalEnchantmentEventLog>()]);
        engine.UnregisterEngineClasses([EngineClass.Of<WaterMasteryEnchantment>(), EngineClass.Of<HatredEnchantment>(), EngineClass.Of<HarmonyEnchantment>(), EngineClass.Of<PowerLeakEnchantment>(), EngineClass.Of<FloodEnchantment>(), EngineClass.Of<AirMasteryEnchantment>()]);
        engine.UnregisterEngineClasses([EngineClass.Of<LifeMasteryEnchantment>(), EngineClass.Of<DeathMasteryEnchantment>(), EngineClass.Of<FireMasteryEnchantment>(), EngineClass.Of<EarthMasteryEnchantment>(), EngineClass.Of<SpellWardEnchantment>()]);
    }

    internal static void UnregisterGlobalTargetSpells(GameEngine engine)
    {
        SpellControl control = engine.GamePack.SpellControl;
        control.UnregisterSpellId(SpellId.FreezeWater);
        control.UnregisterSpellId(SpellId.FireBarrier);
        control.UnregisterSpellId(SpellId.LevelTerrain);
        control.UnregisterSpellId(SpellId.Rejuvenate);
        control.UnregisterSpellId(SpellId.Watcher);
        control.UnregisterSpellId(SpellId.Tornado);
        control.UnregisterSpellId(SpellId.Vortex);
        control.UnregisterSpellId(SpellId.HealingShowers);
        control.UnregisterSpellId(SpellId.SmokeCloud);
        engine.UnregisterEngineClasses([EngineClass.Of<FreezeWaterTokenEvent>(), EngineClass.Of<FrozenWaterHexSprite>(), EngineClass.Of<FireBarrierTokenEvent>(), EngineClass.Of<LevelTerrainTokenEvent>(), EngineClass.Of<RejuvenateTokenEvent>(), EngineClass.Of<WatcherTokenEvent>(), EngineClass.Of<WatcherHexSprite>(), EngineClass.Of<TornadoTokenEvent>(), EngineClass.Of<VortexTokenEvent>(), EngineClass.Of<HealingShowersTokenEvent>(), EngineClass.Of<GlobalTargetSpellTokenEvent>()]);
    }

    internal static void UnregisterSummonSpells(GameEngine engine)
    {
        SpellControl control = engine.GamePack.SpellControl;
        engine.UnregisterEngineClasses([EngineClass.Of<SummonSpellTokenEvent>()]);
        control.UnregisterSpellId(SpellId.SummonSyron);
        control.UnregisterSpellId(SpellId.SummonFrog);
        control.UnregisterSpellId(SpellId.SummonBoar);
        control.UnregisterSpellId(SpellId.SummonAirElemental);
        control.UnregisterSpellId(SpellId.SummonEarthElemental);
        control.UnregisterSpellId(SpellId.SummonFireElemental);
        control.UnregisterSpellId(SpellId.SummonWaterElemental);
        control.UnregisterSpellId(SpellId.SummonGoldDragon);
        control.UnregisterSpellId(SpellId.SummonBlackDragon);
        control.UnregisterSpellId(SpellId.SummonGreatEagle);
        control.UnregisterSpellId(SpellId.SummonFireSprite);
        control.UnregisterSpellId(SpellId.SummonBlackSpider);
        control.UnregisterSpellId(SpellId.SummonMermaid);
    }

    internal static void UnregisterUnitSpells(GameEngine engine)
    {
        SpellControl control = engine.GamePack.SpellControl;
        control.UnregisterSpellId(SpellId.DispelMagic);
        control.UnregisterSpellId(SpellId.Haste);
        control.UnregisterSpellId(SpellId.StoneSkin);
        control.UnregisterSpellId(SpellId.EnchantWeapon);
        control.UnregisterSpellId(SpellId.Fury);
        control.UnregisterSpellId(SpellId.FreeMovement);
        control.UnregisterSpellId(SpellId.Remedy);
        control.UnregisterSpellId(SpellId.UnholyChampion);
        control.UnregisterSpellId(SpellId.HolyChampion);
        control.UnregisterSpellId(SpellId.Concealment);
        control.UnregisterSpellId(SpellId.FireAura);
        control.UnregisterSpellId(SpellId.WaterWalking);
        control.UnregisterSpellId(SpellId.WindWalking);
        control.UnregisterSpellId(SpellId.LiquidForm);
        control.UnregisterSpellId(SpellId.HealingWater);
        control.UnregisterSpellId(SpellId.Bless);
        control.UnregisterSpellId(SpellId.CosmagicSurgery);
        control.UnregisterSpellId(SpellId.DarkGift);
        engine.UnregisterEngineClasses([EngineClass.Of<DispelMagicSpellCombatAction>()]);
    }

    internal static void UnregisterPoisonPlant(GameEngine engine)
    {
        engine.UnregisterEngineClasses([EngineClass.Of<PoisonPlant>(), EngineClass.Of<PoisonPlant.Resource>(), EngineClass.Of<PoisonPlantSpellTokenEvent>()]);
        engine.GamePack.SpellControl.UnregisterSpellId(SpellId.PoisonPlants);
    }

    internal static void UnregisterUnholyGround(GameEngine engine)
    {
        engine.UnregisterEngineClasses([EngineClass.Of<UnholyGround>(), EngineClass.Of<UnholyGround.Resource>(), EngineClass.Of<UnholyGroundSpellTokenEvent>()]);
        engine.GamePack.SpellControl.UnregisterSpellId(SpellId.EvilWoods);
    }
}
