#nullable disable warnings
// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Formats.Tree;

using Aow.Game.Magic;
using Aow.Game.Magic.Spells;

using Aow.Game.Saves;

using Aow.Game.World.Map;

using Aow.Rtl;

namespace Aow.Game.Session;

// name. map stream. scenarios. completed scenario IDs. race history. scenario started. transfer
// settings. current ID. next ID. difficulty. play mode
public class Campaign : EngineObject
{

    // Diplomacy.pas:2246
    public Campaign(CustomNode? owner) : base(owner)
    {
        Stream = new MemoryStream();
        TransferSettings = new CampaignTransferSettings(null) { Holder = CreationHolder() };
        Scenarios = new AoWCampaignScenarioList(null) { Holder = CreationHolder() };
        CompletedScenarios = [];
        RaceHistory = [];
        CurrentScenarioId = -1;
        NextScenarioId = -1;
        ScenarioStarted = false;
        PlayMode = PlayMode.Simultaneous;
        DifficultyLevel = CampaignDifficultyLevel.Normal;
    }

    private string _name = "";

    public MemoryStream Stream { get; }
    public AoWCampaignScenarioList Scenarios { get; }
    public List<int> CompletedScenarios { get; }

    /// <summary>The stored default of <see cref="CompletedScenarios"/>, 0 from the constructor. A load keeps a different one.</summary>
    public int CompletedScenariosDefault { get; private set; }
    public List<byte> RaceHistory { get; }

    /// <summary>The stored default of <see cref="RaceHistory"/>, 0 from the constructor.</summary>
    public byte RaceHistoryDefault { get; private set; }

    public bool ScenarioStarted { get; set; }

    public CampaignTransferSettings TransferSettings { get; }

    public int CurrentScenarioId { get; set; }

    public int NextScenarioId { get; private set; }
    public string FileName { get; set; } = "";

    public CampaignDifficultyLevel DifficultyLevel { get; set; }
    public PlayMode PlayMode { get; set; }

    // Diplomacy.pas:2261
    public override void Dispose()
    {
        Stream?.Dispose();
        TransferSettings?.Dispose();
        Scenarios?.Dispose();
        base.Dispose();
    }

    // Diplomacy.pas:2295
    // The map is the bytes the stream holds (ids 5 and 6). A representable map is the compressed
    // HSM image. A map the image cannot carry is the map's own document. Both are a nested
    // world-hsm document on the tree. An absent map loads as an empty stream, as a stored size
    // of 0 does.
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        if (persister.Loading)
        {
            byte[] image = persister.NestedDocument("Map", profile: "world-hsm", image: []);
            Stream.SetLength(image.Length);
            image.CopyTo(Stream.GetBuffer().AsSpan(start: 0, length: image.Length));
        }
        else if (!persister.Translating())
        {
            // The original ReadWrite leaves out the map under text only (the translate stream).
            _ = persister.NestedDocument("Map", profile: "world-hsm", image: Stream.GetBuffer().AsSpan(start: 0, length: (int)Stream.Length).ToArray());
        }

        persister.Object("TransferSettings", objectValue: TransferSettings);
        persister.Object("Scenarios", objectValue: Scenarios);
        _name = persister.String("Name", value: _name);
        CurrentScenarioId = persister.Int32("CurrentScenarioId", value: CurrentScenarioId);
        CompletedScenariosDefault = persister.Int32List(name: "CompletedScenarios", list: CompletedScenarios, defaultValue: CompletedScenariosDefault);
        ScenarioStarted = persister.Boolean("ScenarioStarted", value: ScenarioStarted);
        RaceHistoryDefault = persister.ByteList(name: "RaceHistory", list: RaceHistory, defaultValue: RaceHistoryDefault);
        PlayMode = persister.Enum("PlayMode", value: PlayMode);
        DifficultyLevel = persister.Enum("DifficultyLevel", value: DifficultyLevel);
        if (persister.Loading)
        {
            foreach (CampaignScenario? scenario in Scenarios)
            {
                if (scenario.Id == 0)
                {
                    int uniqueId = Scenarios.CreateUniqueId();
                    scenario.Id = uniqueId;
                }
            }
        }

        if (persister.Loading && CompletedScenarios.Count == 0 && !ScenarioStarted)
        {
            PlayMode = PlayMode.Simultaneous;
        }
    }

    // Diplomacy.pas:2271
    public override void Clear()
    {
        base.Clear();
        Stream.Clear();
        TransferSettings.Clear();
        Scenarios.Clear();
        CurrentScenarioId = -1;
        CompletedScenarios.Clear();
        RaceHistory.Clear();
    }

    // Diplomacy.pas:2282
    public virtual CampaignScenario CreateScenario() => new(null) { Holder = CreationHolder() };

    // Diplomacy.pas:2413
    // The name takes the extension the host writes for a campaign save (own-formats.md 4.2).
    public virtual string GetAutoSaveFileName(CampaignAutoSaveType auto) => GetEngine().StrategicMap.MapName + FileBoundary.WriteExtension(DocumentKind.CampaignSave);

    // Diplomacy.pas:2330
    public virtual void SelectNextScenario(int id) => NextScenarioId = id;

    // Diplomacy.pas:2333
    public virtual void ResetNextScenario() => NextScenarioId = -1;

    // Diplomacy.pas:2336
    public virtual void StartScenario(int id, Action<object, int, int>? progress)
    {
        Stream.Clear();
        NextScenarioId = -1;
        CurrentScenarioId = id;
    }

    // Diplomacy.pas:2343
    public virtual void SetupScenario()
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        sbyte player = (sbyte)(strategicMap.Players.Count - 1);
        while (player > 1 && strategicMap.Players.GetPlayers(player).PlayerType != PlayerType.Human)
        {
            player = (sbyte)(player - 1);
        }

        int level = 1 + (CompletedScenarios.Count / 4);
        for (int i = 1, last = GetEngine().StrategicMap.Players.Count - 1; i <= last; i++)
        {
            if (i != player)
            {
                foreach (CatalogSlot<Spell?> spellRow in CatalogSequence.Forward(GetEngine().GamePack.SpellControl.RegisteredSpells))
                {
                    int j = spellRow.Slot;
                    Spell? spell = GetEngine().GamePack.SpellControl[SpellId.FromInt32(j)];
                    bool condition = spell is not null && spell.SpellLevel <= level;
                    if (condition)
                    {
                        int spherePicks = GetEngine().StrategicMap.Players.GetPlayers(i).Leader.GetSpherePicks(spell.MagicSphere);
                        condition = spell.SpellLevel <= spherePicks;
                    }

                    if (condition)
                    {
                        if (GetEngine().StrategicMap.Players.GetPlayers(i).MagicControl.Spells.IndexOf(j) == -1)
                        {
                            GetEngine().StrategicMap.Players.GetPlayers(i).MagicControl.Spells.Add(j);
                        }
                    }
                }
            }
        }

        StrategicMap engineStrategicMap = GetEngine().StrategicMap;
        for (int i = 1, last = engineStrategicMap.Players.Count - 1; i <= last; i++)
        {
            if (engineStrategicMap.Players.GetPlayers(i).PlayerType != PlayerType.Human && engineStrategicMap.Players.GetDiplomaticRelation(PlayerId.FromOriginal((sbyte)i), otherPlayer: PlayerId.FromOriginal(player)) != DiplomaticRelation.Alliance)
            {
                if (DifficultyLevel == CampaignDifficultyLevel.Easy)
                {
                    switch (engineStrategicMap.Players.GetPlayers(i).PlayerType)
                    {
                        case PlayerType.Cpu2:
                            engineStrategicMap.Players.GetPlayers(i).PlayerType = PlayerType.Cpu1;
                            break;
                        case PlayerType.Cpu3:
                            engineStrategicMap.Players.GetPlayers(i).PlayerType = PlayerType.Cpu2;
                            break;
                        case PlayerType.Cpu4:
                            engineStrategicMap.Players.GetPlayers(i).PlayerType = PlayerType.Cpu3;
                            break;
                        case PlayerType.Cpu5:
                            engineStrategicMap.Players.GetPlayers(i).PlayerType = PlayerType.Cpu3;
                            break;
                        case PlayerType.Human:
                        case PlayerType.Cpu1:
                        case PlayerType.Independent:
                        case PlayerType.Free:
                        default:
                            break;
                    }
                }

                if (DifficultyLevel == CampaignDifficultyLevel.Hard)
                {
                    switch (engineStrategicMap.Players.GetPlayers(i).PlayerType)
                    {
                        case PlayerType.Cpu1:
                            engineStrategicMap.Players.GetPlayers(i).PlayerType = PlayerType.Cpu3;
                            break;
                        case PlayerType.Cpu2:
                            engineStrategicMap.Players.GetPlayers(i).PlayerType = PlayerType.Cpu4;
                            break;
                        case PlayerType.Cpu3:
                            engineStrategicMap.Players.GetPlayers(i).PlayerType = PlayerType.Cpu5;
                            break;
                        case PlayerType.Cpu4:
                            engineStrategicMap.Players.GetPlayers(i).PlayerType = PlayerType.Cpu5;
                            break;
                        case PlayerType.Human:
                        case PlayerType.Independent:
                        case PlayerType.Free:
                        case PlayerType.Cpu5:
                        default:
                            break;
                    }
                }
            }
        }

        engineStrategicMap.SetupPlayerControl(PlayMode, connection: PlayerConnectionType.Local);
        for (int r = 0, last = GetEngine().StrategicMap.Races.Count - 1; r <= last; r++)
        {
            StrategicMap getRaceStrategicMap = GetEngine().StrategicMap;
            if (getRaceStrategicMap.Races.GetRace(r) is not null)
            {
                Race? race = getRaceStrategicMap.Races.GetRace(r);
                if (race is not null)
                {
                    for (int i = 0; i <= 11; i++)
                    {
                        if (((RaceHistory.IndexOf((byte)i) != -1 || i == GetEngine().StrategicMap.Players.GetPlayers(player).PlayerRace) && GetEngine().StrategicMap.Players.GetPlayers(player).PlayerRace == r) || ((RaceHistory.IndexOf((byte)r) != -1 || GetEngine().StrategicMap.Players.GetPlayers(player).PlayerRace == r) && i == GetEngine().StrategicMap.Players.GetPlayers(player).PlayerRace))
                        {
                            // A race with no relation row (race index outside 0 to 11) reads the stored default, as TByteList.Get does.
                            int relation = race.DefaultRelations.ItemOrDefault(i, defaultValue: race.DefaultRelationsDefault);
                            switch (relation)
                            {
                                case 0:
                                    relation = 3;
                                    break;
                                case 1:
                                    relation = 3;
                                    break;
                                case 2:
                                    relation = 4;
                                    break;
                                case 3:
                                    relation = 4;
                                    break;
                                default:
                                    break;
                            }

                            // The same race grows its row, and the gap takes the stored default, as TByteList.Put does.
                            race.DefaultRelations.SetGrowing(i, value: (byte)relation, fill: race.DefaultRelationsDefault);
                        }
                    }
                }
            }
        }

        StrategicMap alliedVictoryStrategicMap = GetEngine().StrategicMap;
        alliedVictoryStrategicMap.AlliedVictory = alliedVictoryStrategicMap.CampaignSettings.AlliedVictory;
        TransferSettings.ExecuteSelection();
        ScenarioStarted = true;
    }

    // Diplomacy.pas:2416
    public virtual void FinishScenario()
    {
        ScenarioStarted = false;
        CompletedScenarios.Add(CurrentScenarioId);
        TransferSettings.Retrieve();
        Stream.Clear();
        StrategicMap strategicMap = GetEngine().StrategicMap;
        sbyte player = (sbyte)(strategicMap.Players.Count - 1);
        while (player > 1 && strategicMap.Players.GetPlayers(player).PlayerType != PlayerType.Human)
        {
            player = (sbyte)(player - 1);
        }

        Player? players = strategicMap.Players.GetPlayers(player);
        if (RaceHistory.IndexOf((byte)players.PlayerRace) == -1)
        {
            Player? fPlayersPlayers = GetEngine().StrategicMap.Players.GetPlayers(player);
            RaceHistory.Add(fPlayersPlayers.PlayerRace.TruncateToByte());
        }

        string fileName = GetAutoSaveFileName(CampaignAutoSaveType.ScenarioFinished);
        GetEngine().SaveCampaign($"{GetEngine().StartupDirectory}Save\\{fileName}");
    }

    // Diplomacy.pas:2432
    public virtual void RestartScenario()
    {
        CurrentScenarioId = CompletedScenarios.Count != 0 ? CompletedScenarios[^1] : 0;

        ScenarioStarted = false;
        Stream.Clear();
    }

    // Diplomacy.pas:2285
    public virtual CampaignScenario AddScenario()
    {
        CampaignScenario result = CreateScenario();
        result.Id = Scenarios.CreateUniqueId();
        result.SetOwner(Scenarios);
        return result;
    }

    // Diplomacy.pas:2292
    public bool ContainsMap => Stream.Length != 0;
}

public enum CampaignDifficultyLevel : byte
{
    Easy = 0, Normal = 1, Hard = 2
}
