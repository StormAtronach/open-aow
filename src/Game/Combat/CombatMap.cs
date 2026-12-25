// Translated from AoWE.pas and AoWTC.pas.
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Game.Audio;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Host;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Combat;

// The combat event lists (TAbstractAoWCombatMap). FPlayers. FCombat. FUnitPositions.
// FSeatedCombatPlayer. FCurrentCombatPlayer. turn/player events. MoveControl. UnitSelection.
// selection/unit events. AI. Effects. Walls. FleeLocations. EndTurnPending. PlaySounds.
// PositionStatus. Round
public class CombatMap : GameMap
{

    public event EventHandler<AbilityActivationEventArgs>? AbilityActivated;

    internal void OnAbilityActivated(AbilityActivation abilityActivation)
    {
        EventHandler<AbilityActivationEventArgs>? handlers = AbilityActivated;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(AbilityActivated));
        handlers?.Invoke(this, e: new AbilityActivationEventArgs(abilityActivation));
    }

    // AoWTC.pas:2183
    public new const int ClassId = 2_228_480;

    public TacticalBattlePlayerList Players { get; }
    // Set with the battle, before its first turn. A reader that runs outside a battle asks CombatOrNull.
    [AllowNull]
    public TacticalBattle Combat { get => field!; private set; }
    public TacticalBattle? CombatOrNull => Combat;
    public UnitPositionControl UnitPositions { get; }
    public sbyte SeatedCombatPlayer { get; private set; }
    public sbyte CurrentCombatPlayer { get; private set; }

    public event EventHandler<PlayerIndexEventArgs>? TurnChanged;

    internal void OnTurnChanged(sbyte combatPlayerIndex) => TurnChanged?.Invoke(this, e: new PlayerIndexEventArgs(combatPlayerIndex));

    [SuppressMessage("Style", "IDE0052:Remove unread private members", Justification = "Public event PlayerChanged keeps this backing field until the port raises it.")]
    private EventHandler? _playerChanged;

    public event EventHandler? PlayerChanged { add => _playerChanged += value; remove => _playerChanged -= value; }

    public event EventHandler<PlayerIndexEventArgs>? SeatedPlayerChanged;

    public CombatMoveControl MoveControl { get; }
    public CombatUnitSelectionControl UnitSelection { get; }

    public event EventHandler<TacticalBattleEventArgs>? BattleEnding;

    internal void OnBattleEnding(TacticalBattle tacticalBattle)
    {
        EventHandler<TacticalBattleEventArgs>? handlers = BattleEnding;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(BattleEnding));
        handlers?.Invoke(this, e: new TacticalBattleEventArgs(tacticalBattle));
    }

    public event EventHandler<TacticalBattleEventArgs>? BattleStarted;

    internal void OnBattleStarted(TacticalBattle tacticalBattle)
    {
        EventHandler<TacticalBattleEventArgs>? handlers = BattleStarted;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(BattleStarted));
        handlers?.Invoke(this, e: new TacticalBattleEventArgs(tacticalBattle));
    }

    public MapObject? CenterViewLocation { get; set; }

    public event EventHandler<HexSpriteEventArgs>? MouseOverTargetChanged;

    internal void OnMouseOverTargetChanged(HexSprite? hexSprite)
    {
        EventHandler<HexSpriteEventArgs>? handlers = MouseOverTargetChanged;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(MouseOverTargetChanged));
        handlers?.Invoke(this, e: new HexSpriteEventArgs(hexSprite));
    }

    // CMapCtrl

    public event EventHandler<TacticalBattleUnitEventArgs>? UnitChanged;

    internal void OnUnitChanged(TacticalBattleUnitHexSprite? tacticalBattleUnitHexSprite)
    {
        EventHandler<TacticalBattleUnitEventArgs>? handlers = UnitChanged;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(UnitChanged));
        handlers?.Invoke(this, e: new TacticalBattleUnitEventArgs(tacticalBattleUnitHexSprite));
    }

    // CMapCtrl
    public BattleAI AI { get; }
    public List<BattleEffectSprite> Effects { get; }
    public List<World.Terrain.CityWall> Walls { get; }
    public List<FleeLocation> FleeLocations { get; }
    public bool EndTurnPending { get; set; }
    public bool PlaySounds { get; set; }

    public byte[] PositionStatus { get; } = new byte[8];

    public int Round { get; private set; }

    private GameEngine? _slotEngine;

    // AoWTC.pas:2213 around AoWHSMap.PAS:914.
    // Every step runs, and the first exception leaves the method. The registration clear names
    // this map, including a dispose outside the engine slot. An older map leaves a newer map in
    // Current and in the engine slot.
    // A map whose constructor threw is disposed half built, so the null tests of its members are live.
    public override void Dispose()
    {
        GameEngine? slotEngine = _slotEngine;
        TeardownSequence teardown = new();
        while (Effects is not null && Effects.Count > 0)
        {
            teardown.Step("remove effect fixed child", step: () =>
            {
                BattleEffectSprite effect = Effects[0];
                _ = DynamicFixedVisibleHexSprite.RemoveChild(effect);
            });
            teardown.Step("remove effect child", step: () =>
            {
                BattleEffectSprite effect = Effects[0];
                _ = DynamicVisibleHexSprite.RemoveChild(effect);
            });
            teardown.Step("dispose effect", step: () => (Effects[0] as IDisposable)?.Dispose());
            teardown.Step("drop effect", step: () => Effects.RemoveAt(0));
        }

        teardown.Step("dispose base", step: DisposeBase);
        teardown.Step("clear ability activated", step: () => AbilityActivated = null);
        teardown.Step("clear registration", step: () => ClearCombatRegistration(slotEngine));
        teardown.Step("dispose unit positions", step: () => UnitPositions?.Dispose());
        teardown.Step("clear turn changed", step: () => TurnChanged = null);
        teardown.Step("clear player changed", step: () => _playerChanged = null);
        teardown.Step("clear seated player changed", step: () => SeatedPlayerChanged = null);
        teardown.Step("clear battle ending", step: () => BattleEnding = null);
        teardown.Step("clear battle started", step: () => BattleStarted = null);
        teardown.Step("clear mouse over target", step: () => MouseOverTargetChanged = null);
        teardown.Step("clear unit changed", step: () => UnitChanged = null);
        teardown.Step("dispose move control", step: () => MoveControl?.Dispose());
        teardown.Step("dispose unit selection", step: () => UnitSelection?.Dispose());
        teardown.Step("clear effects", step: () => Effects?.Clear());
        teardown.Step("clear walls", step: () => Walls?.Clear());
        teardown.Step("clear flee locations", step: () => FleeLocations?.Clear());
        teardown.Step("dispose battle ai", step: () => AI?.Dispose());
        teardown.Step("detach owner", step: () => SetOwner(null));
        teardown.Finish();

        void DisposeBase() => base.Dispose();
    }

    // AoWTC.pas:2222. Current is the static the constructor writes, and the engine slot is the
    // same registration. Each clear runs only when the pointer still holds this map.
    private void ClearCombatRegistration(GameEngine? slotEngine)
    {
        if (Current == this)
        {
            Current = null;
        }

        if (slotEngine?.CombatMap == this)
        {
            slotEngine.CombatMap = null;
        }

        _slotEngine = null;
    }

    // AoWTC.pas:2189
    private protected sealed override void InitializeBeforeInherited(CustomNode? owner)
    {
        Current = this;
        GameEngine? engine = owner?.FindEngine() ?? ConstructionHolder?.FindEngine();
        _slotEngine = engine;
        engine?.CombatMap = this;
    }

    // AoWHSMap.PAS:907, then AoWTC.pas:2186.
    public CombatMap(CustomNode? owner, EngineObject? holder = null) : this(new ConstructionContext { State = holder }, owner, holder) { }

    private protected CombatMap(ConstructionContext? context, CustomNode? owner, EngineObject? holder) : base(context, owner)
    {
        Holder = holder;

        UnitPositions = new UnitPositionControl(null) { Holder = CreationHolder() };
        MoveControl = new CombatMoveControl(this);
        Players = new TacticalBattlePlayerList();
        UnitSelection = new CombatUnitSelectionControl(this);
        Mouse.RectangleSelected += UnitSelection.RectangleSelectEvent;
        Effects = [];
        Walls = [];
        FleeLocations = [];
        AI = new BattleAI(this);
        Mouse.SetCapture(this);
        Mouse.Moved += MouseMoveEvent;
        Mouse.CursorMode = 256;
        for (int i = 0; i <= 7; i++)
        {
            PositionStatus[i] = 2;
        }
    }

    // AoWTC.pas:2249
    public override NodeWalk AttachToEngineBeforeChildren(GameEngine engine)
    {
        if (!Status.Contains(HexSpriteMapStatuses.Editting))
        {
            // A combat map runs a tactical battle, so the current combat is that battle.
            SetCombat((TacticalBattle?)GetEngine().StrategicMap.Combat);
        }

        return base.AttachToEngineBeforeChildren(engine);
    }

    // AoWTC.pas:2240
    public override GameMapMouse CreateMouse() => new CombatMapMouse();

    // AoWTC.pas:2267
    public override void InitializeNewMap()
    {
        for (int x = 6, last = MapContainer.Width - 7; x <= last; x++)
        {
            for (int y = 6, lastY = MapContainer.Height - 7; y <= lastY; y++)
            {
                _ = GetEngine().GamePack.CombatHexes.Place(MapContainer, x.TruncateToSByte(), y.TruncateToSByte(), L: 0, terrainType: 1);
            }
        }

        // The line above read the same engine.
        HexControl control = Engine!.GamePack.HexControl;
        for (int x = 0, last = MapContainer.Width - 1; x <= last; x++)
        {
            for (int y = 0; y <= 5; y++)
            {
                _ = control.Place(MapContainer, x.TruncateToSByte(), y.TruncateToSByte(), L: 0, terrainType: 15);
            }

            for (int y = MapContainer.Height - 6, lastY = MapContainer.Height - 1; y <= lastY; y++)
            {
                _ = control.Place(MapContainer, x.TruncateToSByte(), y.TruncateToSByte(), L: 0, terrainType: 15);
            }
        }

        for (int y = 6, lastY = MapContainer.Height - 7; y <= lastY; y++)
        {
            for (int x = 0; x <= 5; x++)
            {
                _ = control.Place(MapContainer, x.TruncateToSByte(), y.TruncateToSByte(), L: 0, terrainType: 15);
            }

            for (int x = MapContainer.Width - 6, last = MapContainer.Width - 1; x <= last; x++)
            {
                _ = control.Place(MapContainer, x.TruncateToSByte(), y.TruncateToSByte(), L: 0, terrainType: 15);
            }
        }
    }

    // AoWTC.pas:2338
    public override void DrawDynamicScene(ref LockedSurface lockedSurface)
    {
        base.DrawDynamicScene(ref lockedSurface);
        if (FindEngine()?.StrategicMapOrNull is not null)
        {
            DrawFog(lockedSurface);
        }

        if (ShowGrid)
        {
            DrawGrid(lockedSurface);
        }

        DrawMoveRoute(lockedSurface);
        if (Mouse.SelectionRectangle.Left != -1)
        {
            DrawSelectionRectangle(ViewPixelX, ViewPixelY, R: Mouse.SelectionRectangle, lockedSurface);
        }
    }

    // AoWTC.pas:2429
    public override void NewFrame()
    {
        if (!Status.Contains(HexSpriteMapStatuses.Editting))
        {
            int index = 0;
            while (index < Effects.Count)
            {
                BattleEffectSprite effect = Effects[index];
                if (effect.Done)
                {
                    _ = DynamicFixedVisibleHexSprite.RemoveChild(effect);
                    _ = DynamicVisibleHexSprite.RemoveChild(effect);
                    effect.Dispose();
                    Effects.RemoveAt(index);
                }
                else
                {
                    index += 1;
                }
            }
        }

        base.NewFrame();
        if (!Status.Contains(HexSpriteMapStatuses.Editting) && CombatOrNull is not null)
        {
            UpdateCursor();
            // AoWTC.pas:2447. HandSeatToAI keeps a real human on the Auto checkbox and lets a driven human use the battle AI.
            // The seat type and the two presence checks run only after EndTurnPending, matching the original short-circuit.
            PlayerType CurrentSeatType() => GetEngine().StrategicMap.Players.GetPlayers(CurrentPlayer).PlayerType;
            bool HostIsPresent() => GetEngine().StrategicMap.PlayerCommunicator.PlayerCommunicationControl.GetPlayers(Combat.HostPlayer).ConnectionMode != ConnectionMode.Remote;
            bool CurrentSeatIsPresent() => GetEngine().StrategicMap.PlayerCommunicator.PlayerCommunicationControl.GetPlayers(PlayerIdExtensions.ToOriginal(CurrentPlayer)).ConnectionMode != ConnectionMode.Remote;
            if (!HeadlessHooks.SuppressAI && EndTurnPending && ((HeadlessHooks.HandSeatToAI(CurrentSeatType()) && HostIsPresent()) || (Players.GetPlayers(CurrentCombatPlayer).Auto && CurrentSeatIsPresent())))
            {
                switch (AI.Status)
                {
                    case BattleAI.AIStatus.Idle:
                        GetEngine().OutputDebugString($"AI for Player {CurrentPlayer.ToOriginal().ToString(CultureInfo.InvariantCulture)} turn begins.");
                        AI.BeginTurn();
                        break;
                    case BattleAI.AIStatus.Busy:
                        AI.ContinueTurn();
                        break;
                    case BattleAI.AIStatus.Done:
                        if (EndTurn(true))
                        {
                            AI.Status = BattleAI.AIStatus.Idle;
                            GetEngine().OutputDebugString($"AI for Player {CurrentPlayer.ToOriginal().ToString(CultureInfo.InvariantCulture)} turn ends.");
                        }

                        break;
                    default:
                        break;
                }
            }
        }
    }

    // AoWTC.pas:2515
    public override void DropHeroItem(Hero hero, Item item)
    {
        int x = -1;
        int y = -1;
        int mapLevel = -1;
        int index = Combat.CombatData.GetCount();
        while (index != 0 && x == -1)
        {
            index -= 1;
            // A hero below deck has no sprite on the map.
            if (Combat.CombatData.GetObjects(index) is TacticalBattleUnit { UnitHexSpriteOrNull: { } sprite } unit && unit.Troop == hero)
            {
                x = sprite.HexX;
                y = sprite.HexY;
                mapLevel = 0;
            }
        }

        if (x > -1)
        {
            ItemHexSprite? hexSprite = MapContainer.GetField(x, y, mapLevel).FindOwnedChild<ItemHexSprite>(ItemHexSprite.ClassId);
            if (hexSprite is null)
            {
                hexSprite = new TacticalBattleItemHexSprite(null) { Holder = CreationHolder() };
                // { Original bug: a failed placement leaves the new item sprite allocated. }
                if (GetEngine().CombatMap.PlaceHex(hexSprite, x, y, L: mapLevel))
                {
                    item.SetOwner(hexSprite.Items);
                }
            }
            else
            {
                item.SetOwner(hexSprite.Items);
            }
        }
    }

    // AoWTC.pas:2544
    public override ItemList? GetHeroItemsOnGround(Hero hero)
    {
        int y = default;
        int mapLevel = default;
        GetUnitLocation(hero, out int x, ref y, ref mapLevel);
        if (x > -1)
        {
            ItemHexSprite? hexSprite = MapContainer.GetField(x, y, mapLevel).FindOwnedChild<ItemHexSprite>(ItemHexSprite.ClassId);
            if (hexSprite is not null)
            {
                return hexSprite.Items;
            }
        }

        return null;
    }

    // AoWTC.pas:2243
    public void SetCombat(TacticalBattle? combat)
    {
        Combat = combat;
        if (CombatOrNull is not null)
        {
            Players.Players = Combat.CombatData.Players;
        }
    }

    // AoWTC.pas:2256
    public void MouseMoveEvent(object? sender, EventArgs e)
    {
        if (!GetEngine().CombatMap.Status.Contains(HexSpriteMapStatuses.Editting) && !Players.GetPlayers(CurrentCombatPlayer).Auto && Mouse.HexX != -1 && Mouse.HexY != -1 && Mouse.Capture is null)
        {
            Mouse.CursorMode = 0;
            int hexY = Mouse.HexY;
            int hexX = Mouse.HexX;
            TacticalBattleUnitHexSprite? hexSprite = MapContainer.MapLevels[0].Field[hexX, hexY].FindOwnedChild<TacticalBattleUnitHexSprite>(TacticalBattleUnitHexSprite.ClassId);
            if (hexSprite is not null)
            {
                Mouse.CursorMode = 257;
            }
        }
    }

    // AoWTC.pas:2288
    public void SetSeatedCombatPlayer(sbyte combatPlayerIndex)
    {
        SeatedCombatPlayer = combatPlayerIndex;
        if (combatPlayerIndex == -1)
        {
            SetSeatedPlayer(null);
        }
        else
        {
            SetSeatedPlayer(PlayerId.FromOriginal(Combat.CombatData.Players.GetPlayers(SeatedCombatPlayer).Player));
        }

        EventHandler<PlayerIndexEventArgs>? handlers = SeatedPlayerChanged;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(SeatedPlayerChanged));
        handlers?.Invoke(this, e: new PlayerIndexEventArgs(CurrentCombatPlayer));
    }

    // AoWTC.pas:2296
    public void NewTurn(sbyte combatPlayerIndex)
    {
        CurrentCombatPlayer = combatPlayerIndex;
        if (combatPlayerIndex == 0)
        {
            Round += 1;
        }

        SetCurrentPlayer(PlayerId.FromOriginal(Players.GetPlayers(CurrentCombatPlayer).Player));
        Combat.NewTurn((byte)CurrentCombatPlayer);
        UnitSelection.Unselect();
        GetEngine().StrategicMap.TokenManager.TokenExecutor.ActivateTokenControl(PlayerIdExtensions.ToOriginal(CurrentPlayer));
        if (Players.GetPlayers(CurrentCombatPlayer).Player == 0)
        {
            string independentsText = AbilityRules.TranslateResourceString(GetEngine(), S: s_independentsText);
            string beginRound = AbilityRules.TranslateResourceString(GetEngine(), S: s_beginRoundText);
            ShowMessage($"{independentsText} {beginRound}");
        }
        else
        {
            TacticalBattlePlayer combatPlayer = Players.GetPlayers(CurrentCombatPlayer);
            Player? turnPlayer = GetEngine().StrategicMap.Players.GetPlayers(combatPlayer.Player);
            string raceNamesPlural = AbilityRules.TranslateResourceString(GetEngine(), S: GameTables.RaceNamesPluralTexts[turnPlayer.PlayerRace]);
            string beginRound = AbilityRules.TranslateResourceString(GetEngine(), S: s_beginRoundText);
            ShowMessage($"{raceNamesPlural} {beginRound}");
        }

        TacticalBattlePlayer newPlayer = Players.GetPlayers(CurrentCombatPlayer);
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.Players.GetPlayers(newPlayer.Player).PlayerType == PlayerType.Human)
        {
            TacticalBattlePlayer combatPlayer = Players.GetPlayers(CurrentCombatPlayer);
            if (strategicMap.PlayerCommunicator.PlayerCommunicationControl.GetPlayers(combatPlayer.Player).ConnectionMode != ConnectionMode.Remote)
            {
                SetSeatedCombatPlayer(CurrentCombatPlayer);
                if (Players.GetPlayers(CurrentCombatPlayer).LastX == 0)
                {
                    TacticalBattleUnit? unit = GetNextUnit(null, allUnits: true, forward: true);
                    if (unit is not null)
                    {
                        int hexX = unit.UnitHexSprite.HexX;
                        Players.GetPlayers(CurrentCombatPlayer).LastX = hexX;
                        int hexY = unit.UnitHexSprite.HexY;
                        Players.GetPlayers(CurrentCombatPlayer).LastY = hexY;
                        if (ExplorationEnabled)
                        {
                            for (int i = 0, last = Players.GetCount() - 1; i <= last; i++)
                            {
                                if (CurrentCombatPlayer != i)
                                {
                                    int unitHexX = unit.UnitHexSprite.HexX;
                                    Players.GetPlayers((sbyte)i).LastX = unitHexX;
                                    int unitHexY = unit.UnitHexSprite.HexY;
                                    Players.GetPlayers((sbyte)i).LastY = unitHexY;
                                }
                            }
                        }
                    }
                }

                TacticalBattlePlayer seatedPlayer = Players.GetPlayers(SeatedCombatPlayer);
                CenterViewTo(Players.GetPlayers(SeatedCombatPlayer).LastX, seatedPlayer.LastY, 0);
            }
        }

        _ = AudioPlayback.PlaySample("Sfx\\Events\\NewEvent.wav");
        ITurnCycle.WalkStartCombatTurnBelow(this);
        if (ExplorationEnabled)
        {
            Rect wholeMap = new(0, 0, 65, 58);
            TriggerMapChangedEvent(wholeMap, L: 0);
        }

        UnitSelection.Unselect();
        TurnChanged?.Invoke(this, e: new PlayerIndexEventArgs(CurrentCombatPlayer));
    }

    /// <summary>
    /// The turn of a player without a unit: only what counts by the turns of that player, the states of the
    /// units and the fires (docs/specs/deviations.md section 232). The player on turn stays the same.
    /// </summary>
    public void PassTurn(sbyte combatPlayerIndex)
    {
        sbyte playerOnTurn = CurrentCombatPlayer;
        CurrentCombatPlayer = combatPlayerIndex;
        Combat.NewTurn((byte)combatPlayerIndex);
        ITurnCycle.WalkStartCombatTurnBelow(this);
        CurrentCombatPlayer = playerOnTurn;
    }

    // AoWTC.pas:2348
    public void DrawMoveRoute(in LockedSurface lockedSurface) => UnitSelection.ShowMovePaths(lockedSurface);

    // AoWTC.pas:2351
    public bool EndTurn(bool automatic)
    {
        bool result = false;
        if (!automatic)
        {
            if (GetEngine().StrategicMap.Players.GetPlayers(CurrentPlayer).PlayerType != PlayerType.Human)
            {
                return result;
            }

            CombatMap combatMap = GetEngine().CombatMap;
            if (combatMap.SeatedCombatPlayer != combatMap.CurrentCombatPlayer)
            {
                return result;
            }
        }

        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.TokenManager.PlayerReady(CurrentPlayer))
        {
            TacticalBattleEndTurnTokenEvent? tokenEvent = CreateTacticalBattleEndTurnTokenEvent((sbyte)PlayerIdExtensions.ToOriginal(CurrentPlayer));
            if (tokenEvent is not null)
            {
                // The initialize step below sets it.
                TokenControl tokenControl = null!;
                _ = RefCountedInitialization.Run(tokenEvent, initialize: () => tokenControl = strategicMap.TokenManager.GetTokenControl(CurrentPlayer));
                RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () => tokenControl.AddEvent(tokenEvent));
                result = true;
                EndTurnPending = false;
            }
        }

        return result;
    }

    // AoWTC.pas:2370
    // Intentionally empty in the original.
    public void CancelEndTurn()
    {
    }

    // AoWTC.pas:2373
    public bool GetEndTurnStatus()
    {
        bool result = true;
        for (int i = 0, last = Players.GetCount() - 1; i <= last; i++)
        {
            result = result && Players.GetPlayers((sbyte)i).EndTurn;
        }

        return result;
    }

    // AoWTC.pas:2381
    public TacticalBattleUnit? GetNextUnit(TacticalBattleUnit? unit, bool allUnits, bool forward)
    {
        if (unit is not null && !unit.GetEnabled())
        {
            unit = null;
        }

        TacticalBattleUnit? result = unit;
        int step = forward ? 1 : -1;

        int index = 0;
        int start = 0;
        if (unit is not null)
        {
            int unitIndex = 0;
            while (unitIndex < Combat.CombatData.GetCount())
            {
                if (Combat.CombatData.GetObjects(unitIndex) == unit)
                {
                    index = unitIndex + step;
                    start = unitIndex;
                    unitIndex = Combat.CombatData.GetCount();
                }

                unitIndex += 1;
            }
        }

        while (index < Combat.CombatData.GetCount() && index > -1)
        {
            if (Combat.CombatData.GetObjects(index) is not null && Combat.CombatData.GetObjects(index) is CombatUnit && (allUnits || Combat.CombatData.GetObjects<TacticalBattleUnit>(index).MovePoints > 0) && Combat.CombatData.GetObjects(index).GetEnabled() && Combat.CombatData.GetObjects(index).CombatPlayer == CurrentCombatPlayer)
            {
                result = Combat.CombatData.GetObjects<TacticalBattleUnit>(index);
                index = -10;
            }

            index += step;
        }

        if (result == unit)
        {
            index = forward ? 0 : Combat.CombatData.GetCount() - 1;

            while (index != start && index > -1 && index < Combat.CombatData.GetCount())
            {
                if (Combat.CombatData.GetObjects(index) is not null && Combat.CombatData.GetObjects(index) is CombatUnit && (allUnits || Combat.CombatData.GetObjects<TacticalBattleUnit>(index).MovePoints > 0) && Combat.CombatData.GetObjects(index).GetEnabled() && Combat.CombatData.GetObjects(index).CombatPlayer == CurrentCombatPlayer)
                {
                    result = Combat.CombatData.GetObjects<TacticalBattleUnit>(index);
                    index = -10;
                }

                index += step;
            }
        }

        return result;
    }

    // AoWTC.pas:2466
    public BattleEffectSprite AddEffect(BattleEffectType effectType)
    {
        BattleEffectSprite result = new(null) { Holder = CreationHolder() };
        Effects.Add(result);
        result.Activate();
        result.EffectType = effectType;
        _ = DynamicFixedVisibleHexSprite.AddChild(result);
        return result;
    }

    // AoWTC.pas:2475
    public void UpdateCursor()
    {
        if (!((SeatedPlayer is null || GetEngine().StrategicMap.TokenManager.PlayerReady(SeatedPlayer)) && SeatedPlayer == CurrentPlayer && !Players.GetPlayers(CurrentCombatPlayer).Auto && GetEngine().CombatMap.SeatedCombatPlayer == GetEngine().CombatMap.CurrentCombatPlayer))
        {
            Mouse.Cursor = ((Frame >>> 2) % 4) + 6;
        }
        else
        {
            if (UnitSelection.TacticalBattleUnitHexSprite is not null)
            {
                UnitSelection.UpdateMoveCursor();
            }

            switch (Mouse.CursorMode)
            {
                case 0:
                    Mouse.Cursor = 0;
                    break;
                case 257:
                    Mouse.Cursor = ((Frame >>> 2) % 4) + 52;
                    break;
                case 258:
                    Mouse.Cursor = ((Frame >>> 2) & 1) + 49;
                    break;
                default:
                    break;
            }
        }
    }

    // AoWTC.pas:2489
    public void EndCombat()
    {
        TerminateCombatTokenEvent tokenEvent = RefCountedInitialization.Run(
            () => new TerminateCombatTokenEvent(null),
            initialize: built =>
            {
                built.Holder = CreationHolder();
            });
        RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () => GetEngine().StrategicMap.TokenManager.TokenExecutor.AddSystemEvent(tokenEvent));
    }

    // AoWTC.pas:2497
    public void SelectNextUnit(bool forward)
    {
        if (SeatedCombatPlayer == CurrentCombatPlayer)
        {
            TacticalBattleUnit? unit = GetNextUnit(Players.GetPlayers(SeatedCombatPlayer).LastUnit, allUnits: false, forward);
            if (unit is not null)
            {
                if (UnitSelection.TacticalBattleUnitHexSprite != unit.UnitHexSprite)
                {
                    Players.GetPlayers(SeatedCombatPlayer).LastUnit = unit;
                    int hexY = unit.UnitHexSprite.HexY;
                    CenterViewTo(unit.UnitHexSprite.HexX, hexY, 0);
                    Selection.UnselectLocation();
                    int unitHexY = unit.UnitHexSprite.HexY;
                    HexGeometry.HexToPixel(unit.UnitHexSprite.HexX, unitHexY, out int x, out int y);
                    Selection.SelectLocation(x, y, mapLevel: 0);
                }
            }
        }
    }

    // AoWTC.pas:2557
    // The combat object list holds the wall beside the units. The original casts every object to
    // TTacticalCombatUnit and reads FUnit. On a wall that offset is FWallType, FHitPoints and FLocked,
    // a small integer, so the unit comparison fails and the search continues. The port skips objects
    // that are not tactical units, which has the same result.
    public void GetUnitLocation(Troop unit, out int x, ref int y, ref int level)
    {
        x = -1;
        int index = 0;
        while (index < Combat.CombatData.GetCount())
        {
            if (Combat.CombatData.GetObjects(index) is TacticalBattleUnit combatUnit && combatUnit.Troop == unit && Combat.CombatData.GetObjects(index).GetEnabled())
            {
                x = combatUnit.UnitHexSprite.HexX;
                y = combatUnit.UnitHexSprite.HexY;
                level = 0;
                index = Combat.CombatData.GetCount();
            }
            else
            {
                index += 1;
            }
        }
    }

    // AoWTC.pas:2572
    public void Surrender(sbyte mode)
    {
        if (GetEngine().StrategicMap.TokenManager.PlayerReady(GetEngine().CombatMap.CurrentPlayer) && CurrentCombatPlayer == SeatedCombatPlayer)
        {
            UnitSelection.Unselect();
            // The initialize step below sets it.
            TokenControl tokenControl = null!;
            TacticalBattleEndCombatTokenEvent tokenEvent = RefCountedInitialization.Run(
                CreateTacticalBattleEndCombatTokenEvent,
                initialize: built => tokenControl = GetEngine().StrategicMap.TokenManager.GetTokenControl(CurrentPlayer));
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () => tokenControl.AddEvent(tokenEvent));
        }
    }

    private static readonly string s_independentsText = "Independents";

    private static readonly string s_beginRoundText = "begin their round.";

    private TacticalBattleEndCombatTokenEvent CreateTacticalBattleEndCombatTokenEvent()
        => RefCountedInitialization.Run(
            () => new TacticalBattleEndCombatTokenEvent(null),
            initialize: built => built.Holder = CreationHolder());

    private TacticalBattleEndTurnTokenEvent? CreateTacticalBattleEndTurnTokenEvent(sbyte playerNumber)
        => playerNumber != -1 && GetEngine().StrategicMap.TokenManager.PlayerReady(PlayerId.FromOriginal(playerNumber))
            ? RefCountedInitialization.Run(
                () => new TacticalBattleEndTurnTokenEvent(null),
                initialize: built => built.Holder = CreationHolder())
            : null;

    internal static bool PlaceOverviewUnit(CombatMap map, Troop? unit, int position, int index)
    {
        int x = default;
        int y = default;
        OverviewUnitHexSprite hexSprite = new(null) { Holder = map };
        hexSprite.SetU(unit);
        MapCoordinate unitLocation = map.UnitPositions.GetUnitPosition(position, index).Location;
        int startX = unitLocation.X;
        int startY = unitLocation.Y;
        int hexNumber = 0;
        int overlay;
        TacticalBattleUnitHexSprite? occupant;
        do
        {
            HexGeometry.CenterHexNumberToHex(startX, startY, hexNumber: hexNumber, ref x, ref y);
            CombatMap combatMap = map.GetEngine().CombatMap;
            overlay = combatMap.MapContainer.MapLevels[0].Field[x, y].OverlayType.ToOriginal();
            occupant = combatMap.MapContainer.MapLevels[0].Field[x, y].FindOwnedChild<TacticalBattleUnitHexSprite>(TacticalBattleUnitHexSprite.ClassId);
            hexNumber += 1;
        }
        while (!(overlay != 8 && occupant is null));
        bool placed = map.PlaceHex(hexSprite, x, y, L: 0);
        if (!placed)
        {
            hexSprite.Dispose();
        }

        return placed;
    }

    internal static CombatMap? Current { get; set; }
}
