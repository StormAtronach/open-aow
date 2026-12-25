// Translated from AoWE.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Combat.Actions;
using Aow.Game.Draw;
using Aow.Game.Host;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Rtl;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiAssert;
using static Aow.Rtl.DelphiRandom;
using static Aow.Rtl.DelphiStrings;

namespace Aow.Game.Combat;

// FCombatStatus. CombatData. NextCombatObjectId. FResult. Logbook. Sides. Executed.
// ExecutedLock. OnExecuted. Terminated. OnTerminated. FVisibilityMode
public partial class Battle : EngineObject
{

    // Combat.pas:6067
    public Battle(CustomNode? owner) : base(owner)
    {
        CombatSide attackingSide = new(null) { Holder = CreationHolder() };
        Sides[(int)CombatSideIndex.Attacker] = attackingSide;
        CombatSide defendingSide = new(null) { Holder = CreationHolder() };
        Sides[(int)CombatSideIndex.Defender] = defendingSide;
        Sides[(int)CombatSideIndex.Attacker].SideIndex = 0;
        Sides[(int)CombatSideIndex.Defender].SideIndex = 1;
        Sides[(int)CombatSideIndex.Attacker].Opponent = Sides[(int)CombatSideIndex.Defender];
        Sides[(int)CombatSideIndex.Defender].Opponent = Sides[(int)CombatSideIndex.Attacker];
        CombatData = new CombatData(null) { Holder = CreationHolder() };
        Logbook = RefCountedInitialization.Run(
            () => new CombatLogbook(null),
            initialize: logbook => logbook.Holder = CreationHolder());
        try
        {
            Clear();
        }
        catch
        {
            RefCountedInitialization.ReleaseOnFailure(Logbook);
            Logbook = null;
            throw;
        }
    }

    public CombatStatuses Status { get; set; }
    public CombatData CombatData { get; init; }

    private int _nextCombatObjectId;

    public CombatResult CombatResult { get; protected set; }

    // The constructor makes it, and a stored battle loads its own.
    [AllowNull]
    public CombatLogbook Logbook { get => field!; private set; }

    public CombatSide[] Sides { get; } = new CombatSide[2];

    public event EventHandler? Executed;

    private int _executedLock;

    private Action<Battle>? _executed;

    internal void SetExecutedHandler(Action<Battle> handler) => _executed = handler;

    public bool Terminated { get; private set; }

    private NotifyEvent<Battle>? _terminated;

    protected void SetTerminatedHandler(NotifyEvent<Battle> handler) => _terminated = handler;

    public byte ExplorationSite { get; set; }

    // The items of the site. The battle map lays them out, and it returns what is left on its field.
    public ItemList? Items { get; set; }

    // Combat.pas:6082
    public override void Dispose()
    {
        TeardownSequence teardown = new();
        teardown.Step("deactivate", step: () =>
        {
            if (Status.Contains(CombatStatuses.Activated))
            {
                Deactivate();
            }
        });
        teardown.Step("finalize", step: () =>
        {
            if (Status.Contains(CombatStatuses.Executing))
            {
                Finalize();
            }
        });
        Executed = null;
        teardown.Step("dispose attacker side", step: Sides[(int)CombatSideIndex.Attacker].Dispose);
        teardown.Step("dispose defender side", step: Sides[(int)CombatSideIndex.Defender].Dispose);
        teardown.Step("dispose combat data", step: CombatData.Dispose);
        teardown.Step("release logbook", step: () => _ = Logbook.Release());
        teardown.Step("dispose base", step: DisposeBase);
        teardown.Finish();

        void DisposeBase() => base.Dispose();
    }

    // Combat.pas:6103
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        persister.Object("AttackerSide", objectValue: Sides[(int)CombatSideIndex.Attacker]);
        persister.Object("DefenderSide", objectValue: Sides[(int)CombatSideIndex.Defender]);
        Logbook = persister.Created("Logbook", objectValue: Logbook);
        persister.Object("CombatData", objectValue: CombatData);
    }

    // Combat.pas:6134
    public override void Clear()
    {
        base.Clear();
        Logbook.Clear();
        _nextCombatObjectId = 1;
        CombatData.Clear();
        Status = CombatStatuses.None;
    }

    // Combat.pas:6625
    public virtual void UpdateStatus()
    {
        int attackers = Sides[(int)CombatSideIndex.Attacker].GetUndestroyedConquerObjects();
        int defenders = Sides[(int)CombatSideIndex.Defender].GetUndestroyedConquerObjects();
        if (attackers != 0 && defenders == 0)
        {
            CombatResult = CombatResult.Victory;
        }
        else
        {
            if (attackers == 0 && defenders != 0)
            {
                CombatResult = CombatResult.Defeat;
            }
            else
            {
                if (attackers == 0 && defenders == 0)
                {
                    CombatResult = CombatResult.BothDefeated;
                }
                else
                {
                    if (attackers != 0 && defenders != 0 && CombatResult != CombatResult.Undecided)
                    {
                        CombatResult = CombatResult.CannotInflictDamage;
                    }
                }
            }
        }

        switch ((int)CombatResult)
        {
            case >= 4 and <= 5:
                {
                    for (int i = CombatData.GetCount() - 1; i >= 0; i--)
                    {
                        if (CombatData.GetObjects(i).Status.Contains(CombatObjectStatuses.Fled))
                        {
                            CombatResult = CombatResult.Fled;
                        }
                    }
                }

                break;
            default:
                break;
        }
    }

    // Combat.pas:6227
    public virtual void ObjectDestroyed(CombatObject combatObject)
    {
        for (int i = CombatData.GetCount() - 1; i >= 0; i--)
        {
            CombatData.GetObjects(i).ObjectDestroyed(combatObject);
        }

        EventHandler? handlers = Executed;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(Executed));
        handlers?.Invoke(this, e: EventArgs.Empty);
        CheckTerminate();
    }

    // Combat.pas:6218
    public virtual void ObjectSideChanged(CombatObject combatObject)
    {
        for (int i = CombatData.GetCount() - 1; i >= 0; i--)
        {
            if (!combatObject.Status.Contains(CombatObjectStatuses.Destroyed))
            {
                CombatData.GetObjects(i).ObjectSideChanged(combatObject);
            }
        }

        CheckTerminate();
    }

    // Combat.pas:6163
    public virtual CombatUnit CreateCombatUnit()
    {
        return new FastBattleUnit(null)
        {
            Holder = CreationHolder(),
            Id = CreateUniqueCombatObjectId()
        };
    }

    // Combat.pas:6289
    public virtual CombatPlayer CreateCombatPlayer() => new(null) { Holder = CreationHolder() };

    // Combat.pas:6143
    public virtual bool Setup(byte attackerPlayerNumber, int attackerRelation, int attackerX, int attackerY, int attackerL, byte defenderPlayer, int defenderRelation, int x, int y, int L, bool logActions)
    {
        Clear();
        Status = logActions
            ? Status | CombatStatuses.LogCombatActions
            : Status & ~CombatStatuses.LogCombatActions;

        CombatData data = CombatData;
        data.Location = new MapCoordinate((sbyte)x, (sbyte)y, (sbyte)L);
        data.AttackerLocation = new MapCoordinate((sbyte)attackerX, (sbyte)attackerY, (sbyte)attackerL);
        data.AttackerPlayer = (sbyte)AddCombatPlayer(attackerPlayerNumber, independentRelation: attackerRelation.TruncateToByte(), side: CombatSideIndex.Attacker);
        data.DefenderPlayer = (sbyte)AddCombatPlayer(defenderPlayer, independentRelation: defenderRelation, side: CombatSideIndex.Defender);
        StrategicMap strategicMap = GetEngine().StrategicMap;
        MapField terrainField = strategicMap.MapContainer.GetField(data.Location.X, data.Location.Y, data.Location.MapLevel);
        data.TerrainAndOverlayTypes[0] = (byte)terrainField.TerrainNumber;
        MapField overlayField = strategicMap.MapContainer.GetField(data.Location.X, data.Location.Y, data.Location.MapLevel);
        data.TerrainAndOverlayTypes[1] = (byte)overlayField.OverlayType.ToOriginal();
        return true;
    }

    // Combat.pas:6619
    public virtual CombatResult Execute()
    {
        RandSeed = GetEngine().StrategicMap.Random(16777215);
        return CombatResult.Idle;
    }

    // Combat.pas:6405
    public virtual void Initialize()
    {
        LockExecuted();
        Status |= CombatStatuses.Executing;
        int wallType = CombatData.Parties.FirstOrDefault(static candidate => candidate is not null && candidate.Wall != 0)?.Wall ?? 0;

        if (wallType != 0)
        {
            CombatWall wall = new(null) { Holder = CreationHolder() };
            wall.Setup(CreateUniqueCombatObjectId(), wallType, combatPlayerIndex: (byte)CombatData.DefenderPlayer);
            CombatData.AddObject(wall);
        }

        if (CombatData.Parties.GetParty(0) is not null)
        {
            // The test above found the party.
            CombatParty party = CombatData.Parties.GetParty(0)!;
            CombatData.WallType = party.Wall;
        }

        CombatData.TurnOrder.Add(CombatData.DefenderPlayer.TruncateToByte());
        byte combatPlayerIndex;
        for (int i = 0, last = CombatData.Players.Count - 1; i <= last; i++)
        {
            combatPlayerIndex = (byte)i;
            if (CombatData.TurnOrder.IndexOf(combatPlayerIndex) == -1 && CombatData.Players.GetPlayers((sbyte)combatPlayerIndex).SideIndex == 1)
            {
                CombatData.TurnOrder.Add(combatPlayerIndex);
            }
        }

        CombatData.TurnOrder.Add(CombatData.AttackerPlayer.TruncateToByte());
        for (int i = 0, last = CombatData.Players.Count - 1; i <= last; i++)
        {
            combatPlayerIndex = (byte)i;
            if (CombatData.TurnOrder.IndexOf(combatPlayerIndex) == -1 && CombatData.Players.GetPlayers((sbyte)combatPlayerIndex).SideIndex == 0)
            {
                CombatData.TurnOrder.Add(combatPlayerIndex);
            }
        }

        for (int i = CombatData.GetCount() - 1; i >= 0; i--)
        {
            CombatData.GetObjects(i).Initialize(this);
        }

        Logbook.SetInitialData(CombatData);
    }

    // Combat.pas:6446
    public virtual void Finalize()
    {
        Assert((Status & (CombatStatuses.Executing | CombatStatuses.Activated)) == CombatStatuses.Executing, message: "Combat Finalize Failure", file: "Combat.pas", line: 6523);
        // Every step runs, and the first failure leaves the method (deviations.md section 260).
        TeardownSequence ending = new();
        ending.Step("end the games of the players without a leader", step: () => EndLostGames(firstIndex: 0));
        int lostGameCount = CombatData.DefeatedLeaders.Count;
        ending.Step("record the final data", step: () => Logbook.SetFinalData(CombatData));
        Status &= ~CombatStatuses.Executing;
        for (int i = CombatData.GetCount() - 1; i >= 0; i--)
        {
            int index = i;
            ending.Step("end the effects of the battle", step: () => CombatData.GetObjects(index).CombatDone());
        }

        // The second time is for a unit that fails while its death ends.
        ending.Step("finish the deaths", step: FinishDeaths);
        ending.Step("finish the deaths again", step: FinishDeaths);
        if (!GateSwitches.EmulateOriginalBugs)
        {
            // A leader that dies here: Decay ends it after the battle, or its death failed before.
            ending.Step("end the games of the players who lost their leader now", step: () => EndLostGames(firstIndex: lostGameCount));
        }

        for (int modeOrdinal = (int)FinalizeMode.Original; modeOrdinal <= (int)FinalizeMode.All; modeOrdinal++)
        {
            FinalizeMode mode = (FinalizeMode)modeOrdinal;
            for (int i = CombatData.GetCount() - 1; i >= 0; i--)
            {
                int index = i;
                ending.Step("place a unit", step: () => FinalizeObject(CombatData.GetObjects(index), mode: mode));
            }
        }

        ending.Step("return the units", step: ReturnUnits);
        ending.Step("remove the empty armies", step: RemoveEmptyArmies);
        ending.Step("write the result", step: () => Logbook.FinalData.Header = GetCombatResultText());
        ending.Step("record the result", step: () => Logbook.FinalData.CombatResult = ((int)CombatResult).TruncateToByte());
        ending.Step("find eliminated players", step: FindEliminatedPlayers);
        ending.Step("end the battle for the structure", step: () =>
        {
            MapCoordinate location = CombatData.Location;
            if (location.X != -1)
            {
                GetEngine().StrategicMap.MapContainer.GetField(location.X, location.Y, location.MapLevel).Visit<PlayerStructure>((structure, visit) => structure.FinalizeCombat(this, visit: visit));
            }
        });
        ending.Step("release the executed lock", step: ReleaseExecutedLock);
        ending.Finish();
    }

    private void EndLostGames(int firstIndex)
    {
        TeardownSequence ending = new();
        for (int i = firstIndex, last = CombatData.DefeatedLeaders.Count - 1; i <= last; i++)
        {
            int defeatedPlayerIndex = CombatData.DefeatedLeaders[i];
            ending.Step("end the game of a player", step: () =>
            {
                CombatPlayer combatPlayer = CombatData.Players.GetPlayers((sbyte)defeatedPlayerIndex);
                GetEngine().StrategicMap.GameOver(PlayerId.FromOriginal(combatPlayer.Player), status: GameOverStatus.Lost);
                Logbook.PlayerEliminated = true;
            });
        }

        ending.Finish();
    }

    private void FindEliminatedPlayers()
    {
        int playerIndex = CombatData.Players.Count;
        while (playerIndex != 0 && !Logbook.PlayerEliminated)
        {
            playerIndex -= 1;
            CombatPlayer combatPlayer = CombatData.Players.GetPlayers((sbyte)playerIndex);
            Player? player = GetEngine().StrategicMap.Players.GetPlayers(combatPlayer.Player);
            int armyIndex = player.Armies.Count;
            bool alive = false;
            while (armyIndex != 0 && !alive)
            {
                armyIndex -= 1;
                alive = player.Armies.GetArmy(armyIndex).Units.FindLastIndex(static troop => troop.GetHitPoints() != 0) != -1;
            }

            Logbook.PlayerEliminated = !alive;
        }
    }

    // Combat.pas:6577
    public virtual void Activate()
    {
        Assert(!Status.Contains(CombatStatuses.Activated), message: "Combat already activated", file: "Combat.pas", line: 6595);
        Status |= CombatStatuses.Activated;
        CombatData.Parties.Activate(this);
        for (int i = CombatData.GetCount() - 1; i >= 0; i--)
        {
            CombatData.GetObjects(i).Activate(this);
        }

        if (Status.Contains(CombatStatuses.Executing))
        {
            for (int i = CombatData.GetCount() - 1; i >= 0; i--)
            {
                CombatData.GetObjects(i).SetupTargets();
            }

            UpdateSidesSettings();
        }
    }

    // Combat.pas:6608
    public virtual void Deactivate()
    {
        Assert(Status.Contains(CombatStatuses.Activated), message: "Combat Failure during Deactivating", file: "Combat.pas", line: 6612);
        // Every step runs, and the first failure leaves the method (deviations.md section 260).
        TeardownSequence deactivation = new();
        // The window of a battle deactivates copies from the logbook. Its battle never executes, and a copy of a dead
        // unit has no mark of its death and keeps its items. Only the battle on the map finishes a death.
        if (Status.Contains(CombatStatuses.Executing))
        {
            deactivation.Step("finish the deaths", step: FinishDeaths);
        }

        Status &= ~CombatStatuses.Activated;
        for (int i = CombatData.GetCount() - 1; i >= 0; i--)
        {
            CombatObject combatObject = CombatData.GetObjects(i);
            // A battle that failed at its start has objects that never joined it.
            if (combatObject.CombatOrNull is not null)
            {
                deactivation.Step("deactivate an object", step: combatObject.Deactivate);
            }
        }

        deactivation.Step("deactivate the parties", step: () => CombatData.Parties.Deactivate(this));
        deactivation.Finish();
    }

    // Combat.pas:6180
    public virtual void NewTurn(byte combatPlayerIndex)
    {
        NewCombatTurnCombatAction action = new(null);
        _ = RefCountedInitialization.Run(action, initialize: () =>
        {
            action.Holder = CreationHolder();
            action.CombatPlayer = combatPlayerIndex;
        });
        RefCountedInitialization.HandOffAndRelease(action, handOff: () => ExecuteCombatAction(action));
        UpdateSidesSettings();
    }

    // Combat.pas:6169
    public virtual void NewRound()
    {
        NewCombatRoundCombatAction action = new(null);
        _ = RefCountedInitialization.Run(action, initialize: () =>
        {
            action.Holder = CreationHolder();
        });
        RefCountedInitialization.HandOffAndRelease(action, handOff: () => ExecuteCombatAction(action));
    }

    // Combat.pas:6094
    public bool LogCombatActions => Status.Contains(CombatStatuses.LogCombatActions);

    // Combat.pas:6097
    public void SetLogCombatActions(int logCombatActions)
    {
        Status = logCombatActions != 0
            ? Status | CombatStatuses.LogCombatActions
            : Status & ~CombatStatuses.LogCombatActions;
    }

    // Combat.pas:6112
    public int Round => CombatData.Round;

    // The tactical AI's damage estimates call these through an unchecked TFastCombat cast in the
    // original. They read only the combat data, so they live on TCombat for both combat kinds.
    // AIGroup.pas:7133
    public int RoundDistance
    {
        get
        {
            int distance = (CombatData.Round - 1) * 2;
            if (CombatData.Players.GetPlayers((sbyte)CombatData.CurrentPlayer).SideIndex == 0)
            {
                distance += 1;
            }

            return distance;
        }
    }

    // AIGroup.pas:7180
    public bool GetWallInBetween(int source, int target)
    {
        if ((source & 0xF) <= 7 && (target & 0xF) <= 7 && CombatData.Wall is not null && !CombatData.Wall.Status.Contains(CombatObjectStatuses.Destroyed))
        {
            source >>>= 4;
            target >>>= 4;
            if (source < 7 && target < 7)
            {
                // The positions of two objects of the battle name the parties that they stand in.
                CombatParty sourceParty = CombatData.Parties.GetParty((byte)source)!;
                CombatParty targetParty = CombatData.Parties.GetParty((byte)target)!;
                return (sourceParty.Wall != 0) ^ (targetParty.Wall != 0);
            }
            else
            {
                return false;
            }
        }
        else
        {
            return false;
        }
    }

    // AIGroup.pas:7195
    public WallSituation GetWallSituation(CombatObject source, CombatObject target)
    {
        return GetWallInBetween(source.Position, target: target.Position)
            ? source.Side == CombatSideIndex.Defender ? WallSituation.Source : WallSituation.Target
            : WallSituation.None;
    }

    public void ExecuteCombatAction(CombatAction action)
    {
        CombatAction.ParticipantStatus status = action.PrepareAndRecordGate(this);
        if (status == CombatAction.ParticipantStatus.Cancel)
        {
            return;
        }

        if (Status.Contains(CombatStatuses.LogCombatActions))
        {
            _ = Logbook.Actions.AddChild(action);
        }

        action.ExecutePrepared(this, status: status);
    }

    // Combat.pas:6121
    public bool PlayerTypeInvolved(PlayerTypes types)
    {
        bool result = false;
        for (int i = 0, last = CombatData.Parties.Count - 1; i <= last; i++)
        {
            if (CombatData.Parties.GetParty((byte)i) is not null)
            {
                // The test above found the party.
                CombatParty party = CombatData.Parties.GetParty((byte)i)!;
                CombatPlayer combatPlayer = CombatData.Players.GetPlayers((sbyte)party.PlayerIndex);
                if (types.Contains(GetEngine().StrategicMap.Players.GetPlayers(combatPlayer.Player).PlayerType.ToFlag()))
                {
                    result = true;
                }
            }
        }

        return result;
    }

    // Combat.pas:6131
    public byte CreateUniqueCombatObjectId()
    {
        byte result = (byte)_nextCombatObjectId;
        _nextCombatObjectId += 1;
        return result;
    }

    // Combat.pas:6177
    public void UpdateSidesSettings()
    {
        Sides[(int)CombatSideIndex.Attacker].UpdateSettings();
        Sides[(int)CombatSideIndex.Defender].UpdateSettings();
    }

    // Combat.pas:6190
    public void NextTurn()
    {
        if (CombatData.TurnOrder.Count != 0)
        {
            int index = CombatData.TurnOrder.IndexOf(CombatData.CurrentPlayer) + 1;
            if (index >= CombatData.TurnOrder.Count)
            {
                index = 0;
            }

            NewTurn(CombatData.TurnOrder[index]);
        }
    }

    // Combat.pas:6201
    public void Terminate()
    {
        if (!Terminated)
        {
            Terminated = true;
            _terminated?.Invoke(this);
        }
    }

    // Combat.pas:6210
    public void CheckTerminate()
    {
        if (!Terminated)
        {
            if (Sides[(int)CombatSideIndex.Attacker].GetUndestroyedConquerObjects() == 0 || Sides[(int)CombatSideIndex.Defender].GetUndestroyedConquerObjects() == 0 || CombatData.DefeatedLeaders.Count != 0)
            {
                Terminate();
            }
        }
    }

    // Combat.pas:6236
    public void SetLogbookHeader(string header)
    {
        UpdateHeaderCombatAction action = new(null);
        _ = RefCountedInitialization.Run(action, initialize: () =>
        {
            action.Holder = CreationHolder();
            action.Header = header;
        });
        RefCountedInitialization.HandOffAndRelease(action, handOff: () => ExecuteCombatAction(action));
    }

    // Combat.pas:6245
    public void AddAdjacentArmies()
    {
        GameEngine engine = GetEngine()!;
        CombatData data = CombatData;
        MapLevel level = engine.StrategicMap.MapContainer.GetMapLevel(data.Location.MapLevel);
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, data.Location.X, data.Location.Y, radius: 0);
        while (walk.Radius <= 1)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height)
            {
                ArmyHexSprite? armyHexSprite = level.GetField(walk.X, walk.Y).GetArmyHexSprite();
                if (armyHexSprite is not null)
                {
                    CombatSideIndex side;
                    if (walk.HexNumber != 0)
                    {
                        CombatPlayer defenderForRelation = data.Players.GetPlayers(data.DefenderPlayer);
                        CombatPlayer defender = data.Players.GetPlayers(data.DefenderPlayer);
                        CombatPlayer attacker = data.Players.GetPlayers(data.AttackerPlayer);
                        side = CombatAbilityTables.GetCombatSide(data.Players.GetPlayers(data.AttackerPlayer).Player, attackerRelation: ((byte)attacker.IndependentRelation).TruncateToSByte(), defender: PlayerId.FromOriginal(defender.Player), defenderRelation: defenderForRelation.IndependentRelation.TruncateToSByte(), playerNumber: (sbyte)PlayerIdExtensions.ToOriginal(armyHexSprite.Army.Player), relation: armyHexSprite.Army.IndependentRelation, engine: engine);
                    }
                    else
                    {
                        side = CombatSideIndex.Defender;
                    }

                    if (side != CombatSideIndex.Neutral)
                    {
                        _ = AddArmy(armyHexSprite.Army, side, walk.X, walk.Y, L: data.Location.MapLevel);
                    }
                }
                else
                {
                    if (walk.HexNumber == 0)
                    {
                        CombatPlayer defender = data.Players.GetPlayers(data.DefenderPlayer);
                        AddEmptyArmy((byte)data.Players.GetPlayers(data.DefenderPlayer).Player, defender.IndependentRelation, walk.X, walk.Y, mapLevel: data.Location.MapLevel);
                    }
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }
    }

    // Combat.pas:6280
    public byte GetPartyPosition(int x, int y, int layer)
    {
        CombatData data = CombatData;
        return layer == data.Location.MapLevel && HexGeometry.DeltaHexToRadius(data.Location.X, data.Location.Y, x, y) <= 1
            ? (byte)HexGeometry.DeltaHexToHexNumberFast(data.Location.X, data.Location.Y, x, y)
            : (byte)7;
    }

    // Combat.pas:6292
    public byte AddCombatPlayer(byte playerNumber, int independentRelation, CombatSideIndex side)
    {
        CombatPlayer combatPlayer = CreateCombatPlayer();
        combatPlayer.SetOwner(CombatData.Players);
        combatPlayer.Player = (sbyte)playerNumber;
        combatPlayer.IndependentRelation = independentRelation;
        combatPlayer.SideIndex = ((int)side).TruncateToByte();
        return (byte)(CombatData.Players.Count - 1);
    }

    private void ProbeCombatArmy(Army army, CombatSideIndex side)
    {
        if (HeadlessHooks.LoadProbe is not { } probe)
        {
            return;
        }

        List<string> defenders = [];
        for (int index = 0; index < army.Units.Count; index++)
        {
            Troop troop = army.Units[index];
            defenders.Add($"{troop.UnitId}:{troop.GetRace()}:{troop.GetAlignment()}");
        }

        MapCoordinate location = army.Location;
        int fieldRelation = location.X < 0
            ? -999
            : GetEngine().StrategicMap.MapContainer.GetField(location.X, location.Y, location.MapLevel).GetIndependentRelation();
        probe($"combat-army day={GetEngine().StrategicMap.Day} side={side} player={PlayerIdExtensions.ToOriginal(army.Player)} relation={army.IndependentRelation} location={location.X},{location.Y},{location.MapLevel} fieldRelation={fieldRelation} defenders={string.Join(",", values: defenders)}");
    }

    internal bool Holds(Troop troop)
    {
        for (int i = 0; i < CombatData.GetCount(); i++)
        {
            if (CombatData.GetObjects(i) is CombatUnit unit && unit.TroopOrNull == troop)
            {
                return true;
            }
        }

        return false;
    }

    // An item without a place on the battlefield goes where the items of the field go at the end: to the list
    // of an exploration site, or on the hex of the battle.
    internal void LeaveItem(Item item)
    {
        ItemList? siteItems = ExplorationSite != 1 ? null : Items;
        if (siteItems is not null)
        {
            item.SetOwner(siteItems);
        }
        else
        {
            _ = item.PlaceOnMap(GetEngine().StrategicMap, (sbyte)CombatData.Location.X, (sbyte)CombatData.Location.Y, level: (sbyte)CombatData.Location.MapLevel);
        }
    }

    // Combat.pas:6303
    public CombatParty AddArmy(Army army, CombatSideIndex side, int x, int y, int L)
    {
        ProbeCombatArmy(army, side);
        // Both can fail, and the first failure is the one to report.
        CombatParty? party = null;
        TeardownSequence addition = new();
        army.BeginUpdate().KeepRaised();
        addition.Step("add the units", step: () =>
        {
            byte combatPlayerIndex = (byte)CombatData.Players.IndexOf((byte)PlayerIdExtensions.ToOriginal(army.Player), relation: army.IndependentRelation.TruncateToByte());
            if (combatPlayerIndex == 255)
            {
                combatPlayerIndex = AddCombatPlayer((byte)PlayerIdExtensions.ToOriginal(army.Player), independentRelation: army.IndependentRelation.TruncateToByte(), side);
            }

            byte position = GetPartyPosition(x, y, layer: L);
            party = CombatData.Parties.CreateParty(this, position, combatPlayerIndex: combatPlayerIndex, x, y, L, army);
            Troop? transporter = army.Transporter(255);
            bool isTransported = transporter is not null && transporter.ValidTerrain(CombatData.TerrainAndOverlayTypes[0].TruncateToSByte(), overlayType: CombatData.TerrainAndOverlayTypes[1].TruncateToSByte());
            int index = 0;
            for (int i = army.Units.Count - 1; i >= 0; i--)
            {
                bool isValid = army.Units.GetUnit(i).ValidTerrain(CombatData.TerrainAndOverlayTypes[0].TruncateToSByte(), overlayType: CombatData.TerrainAndOverlayTypes[1].TruncateToSByte());
                if (isValid || isTransported)
                {
                    CombatUnit unit = CreateCombatUnit();
                    unit.Setup(troop: army.Units.GetUnit(i), id: CreateUniqueCombatObjectId(), side: ((int)side).TruncateToByte(), position: (byte)((position << 4) + index), combatPlayerIndex: combatPlayerIndex);
                    if (!isValid)
                    {
                        unit.Disabled = true;
                        unit.ControlMode &= ~CombatObjectControlModes.ConquerObject;
                    }

                    CombatData.AddObject(unit);
                    index += 1;
                }
            }

            if (x != -1)
            {
                StrategicMap strategicMap = GetEngine().StrategicMap;
                MapField field = strategicMap.MapContainer.GetField(x, y, L);
                CombatData data = CombatData;
                int wall = strategicMap.MapContainer.GetField(data.Location.X, data.Location.Y, data.Location.MapLevel).Ask<PlayerStructure, int>((structure, visit) => structure.GetWallType(field, visit: visit)) ?? 0;
                if (wall != 0)
                {
                    party.Wall = wall.TruncateToByte();
                }
            }
        });
        addition.Step("update the army", step: army.EndUpdate);
        addition.Finish();
        return party!;
    }

    // Combat.pas:6345
    public CombatParty AddArmy(Army army, CombatSideIndex side, int x, int y, int L, byte position)
    {
        ProbeCombatArmy(army, side);
        // Both can fail, and the first failure is the one to report.
        CombatParty? party = null;
        TeardownSequence addition = new();
        army.BeginUpdate().KeepRaised();
        addition.Step("add the units", step: () =>
        {
            byte combatPlayerIndex = (byte)CombatData.Players.IndexOf((byte)PlayerIdExtensions.ToOriginal(army.Player), relation: army.IndependentRelation.TruncateToByte());
            if (combatPlayerIndex == 255)
            {
                combatPlayerIndex = AddCombatPlayer((byte)PlayerIdExtensions.ToOriginal(army.Player), independentRelation: army.IndependentRelation.TruncateToByte(), side);
            }

            party = CombatData.Parties.CreateParty(this, position: (byte)(position << 0), combatPlayerIndex: combatPlayerIndex, x, y, L, army);
            int index = 0;
            for (int i = army.Units.Count - 1; i >= 0; i--)
            {
                CombatUnit unit = CreateCombatUnit();
                unit.Setup(troop: army.Units.GetUnit(i), id: CreateUniqueCombatObjectId(), side: ((int)side).TruncateToByte(), position: (byte)((position << 4) + index), combatPlayerIndex: combatPlayerIndex);
                CombatData.AddObject(unit);
                index += 1;
            }
        });
        addition.Step("update the army", step: army.EndUpdate);
        addition.Finish();
        return party!;
    }

    // Combat.pas:6364
    public void AddEmptyArmy(byte playerNumber, int independentRelation, int x, int y, int mapLevel)
    {
        GameEngine engine = GetEngine()!;
        CombatData data = CombatData;
        byte position = GetPartyPosition(x, y, layer: mapLevel);
        CombatPlayer defenderForRelation = data.Players.GetPlayers(data.DefenderPlayer);
        CombatPlayer defender = data.Players.GetPlayers(data.DefenderPlayer);
        CombatPlayer attacker = data.Players.GetPlayers(data.AttackerPlayer);
        CombatSideIndex side = CombatAbilityTables.GetCombatSide(data.Players.GetPlayers(data.AttackerPlayer).Player, attackerRelation: ((byte)attacker.IndependentRelation).TruncateToSByte(), defender: PlayerId.FromOriginal(defender.Player), defenderRelation: defenderForRelation.IndependentRelation.TruncateToSByte(), playerNumber: (sbyte)playerNumber, relation: independentRelation.TruncateToSByte(), engine: engine);
        byte combatPlayerIndex = (byte)CombatData.Players.IndexOf(playerNumber, relation: independentRelation);
        if (combatPlayerIndex == 255)
        {
            combatPlayerIndex = AddCombatPlayer(playerNumber, independentRelation, side);
        }

        CombatParty party = CombatData.Parties.CreateParty(this, position, combatPlayerIndex: combatPlayerIndex, x, y, mapLevel, army: null);
        StrategicMap strategicMap = engine.StrategicMap;
        MapField field = strategicMap.MapContainer.GetField(x, y, mapLevel);
        int wallType = strategicMap.MapContainer.GetField(x, y, mapLevel).Ask<PlayerStructure, int>((structure, visit) => structure.GetWallType(field, visit: visit)) ?? 0;
        if (wallType != 0)
        {
            party.Wall = wallType.TruncateToByte();
        }
    }

    // Combat.pas:6385
    public void InitializeDefaultArmies(Army army, int x, int y, int L)
    {
        CombatData data = CombatData;
        if (GetPartyPosition(x, y, layer: L) == 7)
        {
            ExplorationSite = 2;
            _ = AddArmy(army, side: CombatSideIndex.Attacker, x, y, L);
            ArmyHexSprite? armyHexSprite = GetEngine().StrategicMap.MapContainer.GetField(data.Location.X, data.Location.Y, data.Location.MapLevel).GetArmyHexSprite();
            if (armyHexSprite is not null)
            {
                _ = AddArmy(armyHexSprite.Army, side: CombatSideIndex.Defender, data.Location.X, data.Location.Y, L: data.Location.MapLevel);
            }
            else
            {
                CombatPlayer defender = data.Players.GetPlayers(data.DefenderPlayer);
                AddEmptyArmy((byte)data.Players.GetPlayers(data.DefenderPlayer).Player, defender.IndependentRelation, data.Location.X, data.Location.Y, mapLevel: data.Location.MapLevel);
            }
        }
        else
        {
            AddAdjacentArmies();
        }
    }

    // Combat.pas:6568
    public void LockExecuted() => _executedLock += 1;

    // Combat.pas:6571
    public void UnlockExecuted() => ReleaseExecutedLock();

    // Drops one executed lock. At zero the executed callback runs. A callback that throws
    // while another exception is in flight is logged and that exception continues.
    internal void ReleaseExecutedLock()
    {
        _executedLock -= 1;
        if (_executedLock != 0 || _executed is null)
        {
            return;
        }

        TeardownSequence.RunRelease(name: "executed lock", release: () => _executed(this));
    }

    // Combat.pas:6642
    public string GetCombatResultText()
    {
        string result = GetEngine().StrategicMap.MapContainer.GetField(CombatData.Location.X, CombatData.Location.Y, CombatData.Location.MapLevel).Fold<PlayerStructure, string>("", fold: (current, structure, visit) => structure.GetCombatResultText(this, visit: visit) ?? current);
        if (IsEmpty(result))
        {
            result = CombatResult == CombatResult.Victory
                ? AbilityRules.TranslateResourceString(GetEngine(), S: s_battleWonText)
                : CombatResult == CombatResult.Defeat
                    ? AbilityRules.TranslateResourceString(GetEngine(), S: s_battleLostText)
                    : CombatResult == CombatResult.CannotBreachWall
                        ? AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CannotBreachWallText)
                        : CombatResult == CombatResult.CannotInflictDamage
                            ? AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CannotInflictDamageText)
                            : AbilityRules.TranslateResourceString(GetEngine(), S: s_battleDrawnText);
        }

        return result;
    }

    // Combat.pas:6659
    public bool DefendersAvailable()
    {
        bool result = false;
        int index = 0;
        while (!result && index != CombatData.GetCount())
        {
            CombatObject combatObject = CombatData.GetObjects(index);
            result = combatObject.CombatPlayer != -1
                && CombatData.Players.GetPlayers(combatObject.CombatPlayer).SideIndex == 1
                && !combatObject.Status.Contains(CombatObjectStatuses.Destroyed)
                && combatObject is not CombatUnit { Troop.IsRetired: true };
            index += 1;
        }

        return result;
    }

    private static readonly string s_battleWonText = "Battle Won";
    private static readonly string s_battleLostText = "Battle Lost";
    private static readonly string s_battleDrawnText = "Battle Drawn";
}
