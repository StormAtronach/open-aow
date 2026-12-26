// Translated from ExploreS.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;

using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.World.Structures;

// DefendersMode, Defenders
public partial class ExplorationSite : Structure
{
    public ExplorationSite(CustomNode? owner) : base(owner)
    {
        _defendersMode = ExplorationSiteDefendersMode.Normal;
        _defenders = new DefendersArmy(null) { Holder = CreationHolder() };
    }

    // ExploreS.pas:90
    public new const int ClassId = 132_033;

    private ExplorationSiteDefendersMode _defendersMode;
    private readonly DefendersArmy _defenders;

    internal DefendersArmy GetDefenders() => _defenders;

    // ExploreS.pas:84
    public override void Dispose()
    {
        base.Dispose();
        _defenders.Dispose();
    }

    // ExploreS.pas:293
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        persister.Object("Defenders", objectValue: _defenders);
        _defendersMode = persister.Enum("DefendersMode", value: _defendersMode);
    }

    // ExploreS.pas:351. The defenders come after the site's own handling.
    protected internal override void ForEachForward(EngineNotice notice, Action<EngineObject> visit, Action runAfterChildren)
    {
        base.ForEachForward(notice, visit: visit, runAfterChildren: runAfterChildren);
        visit(_defenders);
    }

    // ExploreS.pas:339
    public override void Activate()
    {
        base.Activate();
        _defenders.Activate();
    }

    // ExploreS.pas:345
    public override void Deactivate()
    {
        _defenders.Deactivate();
        base.Deactivate();
    }

    // ExploreS.pas:217
    public override bool CanSelect(int pixelX, int pixelY)
    {
        if (!GetEngine().StrategicMap.Status.Contains(HexSpriteMapStatuses.Editting))
        {
            HexGeometry.PixelToHex(pixelX, vertical: pixelY, out int hexX, out int hexY);
            return Owner.HexX == hexX && Owner.HexY == hexY && base.CanSelect(pixelX, pixelY);
        }
        else
        {
            return base.CanSelect(pixelX, pixelY);
        }
    }

    // ExploreS.pas:96
    public override int GetTerrainTypeImage(int terrainType)
    {
        if (terrainType < 0 || !Explored || GetEngine().StrategicMap.Day == 0)
        {
            return terrainType;
        }
        else
        {
            int image = terrainType + 100;
            // The image file of a site holds sequences, and not every terrain has an explored one.
            return Resource.ImageSequenceList!.GetImageSequence(image << 0) is not null ? image : terrainType;
        }
    }

    // ExploreS.pas:209
    public override ExecuteResult ExecuteTokenEvent(StructureTokenEvent tokenEvent, TokenExecutor executor)
    {
        ExecuteResult result = base.ExecuteTokenEvent(tokenEvent, executor);
        return tokenEvent.Action == 0 ? ExecuteSearch((CombatType)tokenEvent.Param) ? ExecuteResult.Done : ExecuteResult.DoneHalt : result;
    }

    // ExploreS.pas:326
    public override void NewDay()
    {
        base.NewDay();
        if (GetEngine().StrategicMap.Day == 1 && _defendersMode != ExplorationSiteDefendersMode.UserDefined)
        {
            GenerateDefenders();
        }
    }

    // ExploreS.pas:333
    public override void Update()
    {
        base.Update();
        ApplyStoredTerrainImage();
    }

    // ExploreS.pas:93
    public virtual bool Explored => true;

    // ExploreS.pas:138
    public virtual void SetupCombat(Battle combat, ArmyHexSprite army)
    {
        combat.SetExecutedHandler(CombatExecuted);
        int hexY = army.HexY;
        int hexLevel = army.HexLevel;
        int hexX = HexX;
        int hexY2 = HexY;
        int hexLevel2 = HexLevel;
        int armyHexX = army.HexX;
        _ = combat.Setup((byte)PlayerIdExtensions.ToOriginal(army.Army.Player), attackerRelation: ((sbyte)army.Army.IndependentRelation).TruncateToByte(), armyHexX, hexY, attackerL: hexLevel, defenderPlayer: (byte)PlayerIdExtensions.ToOriginal(_defenders.Player), defenderRelation: _defenders.IndependentRelation.TruncateToByte(), hexX, hexY2, L: hexLevel2, logActions: true);
        int hexY3 = HexY;
        int hexLevel3 = HexLevel;
        int hexX2 = HexX;
        _ = combat.AddArmy(army.Army, side: CombatSideIndex.Attacker, hexX2, hexY3, L: hexLevel3);
        _ = combat.AddArmy(_defenders, side: CombatSideIndex.Defender, -1, -1, L: -1, position: 1);
        combat.ExplorationSite = 1;
    }

    // ExploreS.pas:110
    public virtual void ExecuteSearchDone(CombatType combatType, CombatResult combatResult)
    {
    }

    // ExploreS.pas:148
    public virtual bool ExecuteSearch(CombatType combatType)
    {
        ArmyHexSprite? armyHexSprite = Owner.GetArmyHexSprite();
        if (armyHexSprite is not null && CanSearch(armyHexSprite.Army.Player))
        {
            sbyte player = (sbyte)PlayerIdExtensions.ToOriginal(armyHexSprite.Army.Player);
            if (_defenders.Units.Count == 0)
            {
                ExecuteSearchDone(CombatType.Fast, combatResult: CombatResult.Victory);
            }
            else
            {
                Battle combat;
                CombatEventLog eventValue;
                if (combatType == CombatType.Fast)
                {
                    StrategicMap combatStartMap = GetEngine().StrategicMap;
                    using (combatStartMap.LockGameOverEvent())
                    {
                        combat = combatStartMap.CreateCombat(FastBattle.ClassId);
                        try
                        {
                            SetupCombat(combat, army: armyHexSprite);
                            combat.LockExecuted();
                            try
                            {
                                combat.Initialize();
                                combat.Activate();
                                _ = combat.Execute();
                                combat.Deactivate();
                                combat.Finalize();
                                string name = GetName();
                                // SetupCombat asks for logged actions, so the combat has a logbook.
                                combat.Logbook!.FinalData.Header = $"{name} {combat.Logbook.FinalData.Header}";
                                // The initialization below sets it.
                                EventLogbook? eventValueControl = null;
                                StrategicMap? eventLogMap = null;
                                eventValue = RefCountedInitialization.Run(
                                    () => new CombatEventLog(null, holder: CreationHolder()),
                                    initialize: built =>
                                    {
                                        eventLogMap = GetEngine().StrategicMap;
                                        built.SetCombatLogbook(combat.Logbook);
                                        // The log reads the day and player of its creator engine, so it lands on that engine's map too.
                                        eventValueControl = eventLogMap.Players.GetPlayers(player).EventLogbook;
                                    });
                                RefCountedInitialization.HandOffAndRelease(eventValue, handOff: () =>
                                {
                                    eventValueControl!.AddEvent(eventValue);
                                    if (PlayerIdExtensions.ToOriginal(eventLogMap!.SeatedPlayer) == player && eventLogMap.Players.GetPlayers(player).PlayerType == PlayerType.Human)
                                    {
                                        _ = eventValue.Execute(false, trigger: ExecuteTrigger.Event, done: null);
                                    }
                                });
                            }
                            finally
                            {
                                combat.ReleaseExecutedLock();
                            }

                            GetEngine().StrategicMap.DestroyCombat();
                        }
                        catch
                        {
                            // The next battle starts (docs/specs/deviations.md section 213).
                            combatStartMap.EndFailedCombat();
                            throw;
                        }
                    }
                }
                else
                {
                    combat = GetEngine().StrategicMap.CreateCombat(TacticalBattle.ClassId);
                    try
                    {
                        SetupCombat(combat, army: armyHexSprite);
                        combat.Initialize();
                        combat.Activate();
                        if (combat.Execute() != CombatResult.Busy)
                        {
                            combat.Deactivate();
                            combat.Finalize();
                            string name = GetName();
                            // SetupCombat asks for logged actions, so the combat has a logbook.
                            combat.Logbook!.FinalData.Header = $"{name} {combat.Logbook.FinalData.Header}";
                            // The initialization below sets the logbook. Nothing sets the map, which the original read
                            // from its global, so a combat that ends here fails on the first read of it.
                            EventLogbook? eventValueControl = null;
                            StrategicMap? strategicMap = null;
                            eventValue = RefCountedInitialization.Run(
                                () => new CombatEventLog(null, holder: CreationHolder()),
                                initialize: built =>
                                {
                                    strategicMap = GetEngine().StrategicMap;
                                    built.SetCombatLogbook(combat.Logbook);
                                    // The log reads the day and player of its creator engine, so it lands on that engine's map too.
                                    eventValueControl = strategicMap!.Players.GetPlayers(player).EventLogbook;
                                });
                            RefCountedInitialization.HandOffAndRelease(eventValue, handOff: () =>
                            {
                                eventValueControl!.AddEvent(eventValue);
                                if (PlayerIdExtensions.ToOriginal(strategicMap!.SeatedPlayer) == player && strategicMap.Players.GetPlayers(player).PlayerType == PlayerType.Human)
                                {
                                    _ = eventValue.Execute(false, trigger: ExecuteTrigger.Event, done: null);
                                }
                            });
                            GetEngine().StrategicMap.DestroyCombat();
                        }
                    }
                    catch
                    {
                        GetEngine().StrategicMap.EndFailedCombat();
                        throw;
                    }
                }
            }

            return true;
        }
        else
        {
            return false;
        }
    }

    // ExploreS.pas:258
    public virtual bool Search()
    {
        ArmyHexSprite? armyHexSprite = Owner.GetArmyHexSprite();
        if (armyHexSprite is not null && CanSearch(armyHexSprite.Army.Player))
        {
            // The log reads the day and player of its creator engine, so it lands on that engine's map too.
            StrategicMap strategicMap = GetEngine().StrategicMap;
            PlayerCollection playerList = strategicMap.Players;
            if (playerList.HumanPlayers.Count == 1 || strategicMap.RequestCombatType)
            {
                CombatTypeRequestEventLog request = RefCountedInitialization.Run(
                    () => new CombatTypeRequestEventLog(null, holder: CreationHolder()),
                    initialize: built =>
                    {
                        int hexLevel = HexLevel;
                        int hexY = HexY;
                        built.SetCenterLocation(HexX.TruncateToByte(), hexY.TruncateToByte(), L: hexLevel);
                        built.AttackerPlayer = (sbyte)PlayerIdExtensions.ToOriginal(armyHexSprite.Army.Player);
                        built.DefenderPlayer = 0;
                    });
                RefCountedInitialization.HandOffAndRelease(request, handOff: () => strategicMap.TriggerTypedExecuteEventLog(request, immediate: true, done: RequestCombatTypeCallback));
                return true;
            }
            else
            {
                if (!playerList.GetPlayers(armyHexSprite.Army.Player).GetBusy())
                {
                    // The initialization below sets it.
                    TokenControl? eventControl = null;
                    StructureTokenEvent tokenEvent = RefCountedInitialization.Run(
                        CreateTokenEvent,
                        initialize: built =>
                        {
                            SetupTokenEvent(built);
                            built.Action = 0;
                            built.Param = 1;
                            eventControl = GetEngine().StrategicMap.TokenManager.GetTokenControl(built.Player);
                        });
                    RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () => eventControl!.AddEvent(tokenEvent));
                    return true;
                }
                else
                {
                    return false;
                }
            }
        }
        else
        {
            return false;
        }
    }

    // ExploreS.pas:113
    public void CombatExecuted(Battle combat)
    {
        CombatData data = combat.CombatData;
        // A defender that fails does not keep the next ones from the site (deviations.md section 260).
        TeardownSequence search = new();
        for (int i = 0, last = data.GetCount() - 1; i <= last; i++)
        {
            CombatObject objectValue = data.GetObjects(i);
            if (objectValue is CombatUnit combatUnit && objectValue.GetPlayer() == PlayerId.Independent)
            {
                search.Step("take a defender back", step: () => TakeDefenderBack(combatUnit));
            }
        }

        search.Step("end the search", step: () => ExecuteSearchDone(combat is FastBattle ? CombatType.Fast : CombatType.Tactical, combat.CombatResult));
        search.Finish();
    }

    private void TakeDefenderBack(CombatUnit combatUnit)
    {
        Troop? troop = combatUnit.Troop;
        if (troop is null || troop.IsRetired)
        {
            combatUnit.SetUnit(null);
            return;
        }

        _ = troop.AddRef();
        bool added;
        try
        {
            using (troop.SuspendLeavePlay())
            {
                combatUnit.SetUnit(null);
            }

            // The suspension has ended. Release does not end the troop. A refused defender
            // has no owner and no battle pin, so retire ends it. Release runs first, because
            // a retired troop is disposed and Release rejects a disposed troop.
            added = _defenders.AddUnit(troop);
        }
        catch
        {
            TeardownSequence takeBack = new();
            if (troop.Owner != _defenders)
            {
                takeBack.Step("take a defender back", step: () => _defenders.TakeBack(troop));
            }

            takeBack.Step("release a defender", step: () => _ = troop.Release());
            try
            {
                takeBack.Finish();
            }
            catch (Exception error)
            {
                HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            }

            throw;
        }

        _ = troop.Release();
        if (!added)
        {
            troop.RetireForLeavePlay();
        }
    }

    // ExploreS.pas:230
    public void RequestCombatTypeCallback(CombatTypeRequestEventLog log)
    {
        if (log.CombatType != CombatType.None)
        {
            // The initialization below sets it.
            TokenControl? eventControl = null;
            StructureTokenEvent tokenEvent = RefCountedInitialization.Run(
                CreateTokenEvent,
                initialize: built =>
                {
                    SetupTokenEvent(built);
                    built.Action = 0;
                    built.Param = (int)log.CombatType;
                    eventControl = GetEngine().StrategicMap.TokenManager.GetTokenControl(built.Player);
                });
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () => eventControl!.AddEvent(tokenEvent));
        }
    }

    // ExploreS.pas:246
    public bool CanSearch(PlayerId? player)
    {
        if (!Explored)
        {
            ArmyHexSprite? armyHexSprite = Owner.GetArmyHexSprite();
            return armyHexSprite is not null && armyHexSprite.Army.Player == player;
        }
        else
        {
            return false;
        }
    }

    // ExploreS.pas:300
    public void GenerateDefenders()
    {
        GetEngine().Random.Seed = GetEngine().StrategicMap.DefendersSeed;
        if (_defendersMode == ExplorationSiteDefendersMode.Random)
        {
            _defendersMode = (ExplorationSiteDefendersMode)(GetEngine().Random.Next(3) + 1);
        }

        // Defender lists live on the exploration resource. Another resource throws, as the old cast did.
        ExplorationSiteResource siteResource = GetResource<ExplorationSiteResource>();
        int collection = siteResource.DefenderCollections.GetRandomCollection(GetEngine().Random);
        if (collection != -1)
        {
            UnitIndexList list = new();
            UnitIndexListCollection collections = siteResource.DefenderCollections;
            for (int i = collections.GetCollectionCount(collection) - 1; i >= 0; i--)
            {
                list.Items.Add(collections.GetU(collection, index: i));
            }

            try
            {
                _ = RandomUnits.FillWithRandomUnits(list, _defenders.Units, level: 4, value: (int)_defendersMode * 50, types: UnitTypes.Humanoid | UnitTypes.Creature | UnitTypes.Machine);
            }
            catch (Exception error)
            {
                HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            }

            // { Original silently ignores defender-generation failures. }
        }
    }
}

public enum ExplorationSiteDefendersMode : byte
{
    UserDefined = 0, Low = 1, Normal = 2, High = 3, Random = 4
}
