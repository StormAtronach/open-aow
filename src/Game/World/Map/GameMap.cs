// Translated from HSEngine.pas and AoWE.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Engine;
using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Audio;
using Aow.Game.Draw;
using Aow.Game.Draw.Animations;
using Aow.Game.Draw.Images;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Movement;
using Aow.Graphics;
using Aow.Rtl;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiAssert;
using static Aow.Rtl.DelphiPaths;
using static Aow.Rtl.DelphiStrings;
namespace Aow.Game.World.Map;

// the map. FMouse, FMapContainer, FEngine, FSelection, FStaticVisibleHS, FDynamicVisibleHS (the
// sprites in the view port), FStaticFixedVisibleHS, FDynamicFixedVisibleHS (sprites shown
// wherever the view is), FStaticSceneInvalid, FDynamicSceneInvalid, FVersion,
// _hssFileName, _status, _frame, TerrainChanged, OnCenterView, OnChangeView,
// OnViewLevel, OnProgress, _terrainChangedLockCounter, FrameStarted,
// ViewPortChanged, MapDestroying, HexSpriteChanged, _fileName, _viewPixelX, _viewPixelY,
// FViewL, FViewWidth, FViewHeight (the view port in pixels), FViewXhx, FViewYhx, FViewWidthHX,
// FViewHeightHX (the hexagons it covers). Persisted (ReadWrite): 2 FHSSFileName (rwString, not
// in text streams), 3 FVersion (rwByte of a Shortint copy), 4 FViewXhp, 5 FViewYhp, 6 FViewL
// (rwInteger). FVersion is a guessed name: nothing but ReadWrite touches it. The original's FTimer
// (the Delphi timer node, child slot 5) is gone (issue 185 PE-3-i): no file stores it, nothing
// raised a timer event, and the stored children keep their original slots through ChildSlots
public partial class GameMap : OwningNode, IEngineAttachment
{
    public new const int ClassId = 66_048;

    public GameMap(CustomNode? owner) : this(null, owner) { }

    private protected GameMap(ConstructionContext? context, CustomNode? owner) : base(context, owner)
    {
        Mouse = CreateMouse();
        Mouse.HexSpriteMap = this;
        Selection = new HexSpriteSelection(this);
        Selection.SetControlStyle(EngineServices.Shared);
        StaticVisibleHexSprite = new VisibilityList(this);
        StaticVisibleHexSprite.SetControlStyle(EngineServices.Shared);
        DynamicVisibleHexSprite = new VisibilityList(this);
        DynamicVisibleHexSprite.SetControlStyle(EngineServices.Shared);
        StaticFixedVisibleHexSprite = new VisibilityList(this);
        StaticFixedVisibleHexSprite.SetControlStyle(EngineServices.Shared);
        DynamicFixedVisibleHexSprite = new VisibilityList(this);
        DynamicFixedVisibleHexSprite.SetControlStyle(EngineServices.Shared);
        NewFrameEventsStore = new();
        DestroyEventsStore = new();
        _backHexSelector = new CustomFixedVisibleHexSprite(null, show: ShowBackHexSelector) { Holder = CreationHolder() };
        _frontHexSelector = new CustomFixedVisibleHexSprite(null, show: ShowFrontHexSelector) { Holder = CreationHolder() };
        _hexSelectorVisible = false;
        ExplorationEnabled = true;
        FogEnabled = true;
        SeatedPlayer = PlayerId.Player1;
        FPS = 30;
    }

    private string _hssFileName = "";

    internal event EventHandler<TerrainChangedEventArgs>? TerrainChanged;

    private Action<int, int, int>? _centerView;

    internal void SetCenterViewHandler(Action<int, int, int>? handler) => _centerView = handler;

    private Action<int, int, int>? _changeView;

    internal void SetChangeViewHandler(Action<int, int, int> handler) => _changeView = handler;

    private Action<int>? _viewLevel;

    internal void SetViewLevelHandler(Action<int>? handler) => _viewLevel = handler;

    private ProgressEvent? _progress;

    protected void RaiseProgress(EngineObject sender, string message, int progression) => _progress?.Invoke(sender, message, progression);

    protected bool HasProgressHandlers => _progress is not null;

    internal void SetProgressHandler(ProgressEvent? handler) => _progress = handler;

    private int _terrainChangedLockCounter;

    // Issue 326 keeps the ordered store: the battle effects' frame handlers draw from the shared
    // random sequence, so the order decides which effect takes which number, and a handler can
    // end another sprite's animation during the raise, which the live walk then skips.
    internal EventStore NewFrameEventsStore { get; }

    internal event EventHandler FrameStarted
    {
        add => NewFrameEventsStore.Add(value);
        remove => NewFrameEventsStore.Remove(value);
    }

    internal event EventHandler? ViewPortChanged;

    // Issue 326 keeps the ordered store: a top-level animation disposes itself in DestroyEvent and
    // releases the animations it owns, which unsubscribe during the raise and the live walk skips.
    internal EventStore DestroyEventsStore { get; }

    internal event EventHandler MapDestroying
    {
        add => DestroyEventsStore.Add(value);
        remove => DestroyEventsStore.Remove(value);
    }

    internal event EventHandler<HexSpriteEventArgs>? HexSpriteChanged;

    internal void OnHexSpriteChanged(HexSprite hexSprite)
    {
        EventHandler<HexSpriteEventArgs>? handlers = HexSpriteChanged;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(HexSpriteChanged));
        handlers?.Invoke(this, e: new HexSpriteEventArgs(hexSprite));
    }

    // AoWHSMap.PAS:383 around HSMAP.PAS:37. A map whose constructor threw is disposed half built, so the null tests
    // are live.
    // MapDestroying runs before the base dispose detaches this map. Every step still runs, and the
    // first exception leaves the method. The owner detach is the last step, so the map leaves the
    // child list before that exception reaches the caller.
    public override void Dispose()
    {
        TeardownSequence teardown = new();
        teardown.Step("clear showing message", step: () => ShowingMessage = null);
        teardown.Step("clear map changed", step: () => MapChanged = null);
        teardown.Step("hide hex selector", step: HideHexSelector);
        teardown.Step("dispose back hex selector", step: () => _backHexSelector?.Dispose());
        teardown.Step("dispose front hex selector", step: () => _frontHexSelector?.Dispose());
        teardown.Step("clear scanner icons", step: () => ScannerIconsChanged = null);
        teardown.Step("lock terrain", step: LockTerrainChangedEvent);
        teardown.Step("mark destroying", step: () => Status |= HexSpriteMapStatuses.Destroying);
        teardown.Step("clear selected handlers", step: () => Selection?.ClearSelectedHandlers());
        teardown.Step("clear deselect store", step: () => Selection?.OnDeselectStore.Clear());
        teardown.Step("set selection style", step: () => Selection?.SetControlStyle(EngineServices.Shared));
        teardown.Step("unselect all", step: () => Selection?.UnselectAll());
        teardown.Step("raise destroy events", step: () => DestroyEventsStore?.Raise(this, e: EventArgs.Empty));
        teardown.Step("clear hex sprite changed", step: () => HexSpriteChanged = null);
        teardown.Step("clear static visible", step: () => StaticVisibleHexSprite?.QuickClear());
        teardown.Step("clear dynamic visible", step: () => DynamicVisibleHexSprite?.QuickClear());
        teardown.Step("clear static fixed visible", step: () => StaticFixedVisibleHexSprite?.QuickClear());
        teardown.Step("clear dynamic fixed visible", step: () => DynamicFixedVisibleHexSprite?.QuickClear());
        teardown.Step("release map", step: () => IMapRelease.WalkReleaseMapBelow(this));
        teardown.Step("clear new frame events", step: () => NewFrameEventsStore?.Clear());
        teardown.Step("dispose base", step: DisposeBase);
        teardown.Step("clear hex sprite changed after dispose", step: () => HexSpriteChanged = null);
        teardown.Step("clear terrain changed", step: () => TerrainChanged = null);
        teardown.Step("clear view port changed", step: () => ViewPortChanged = null);
        teardown.Step("clear new frame events after dispose", step: () => NewFrameEventsStore?.Clear());
        teardown.Step("dispose mouse", step: () => Mouse?.Dispose());
        teardown.Step("clear destroy events", step: () => DestroyEventsStore?.Clear());
        teardown.Step("unlock terrain", step: UnlockTerrainChangedEvent);
        teardown.Step("clear showing message after dispose", step: () => ShowingMessage = null);
        teardown.Step("clear map changed after dispose", step: () => MapChanged = null);
        teardown.Step("detach owner", step: () => SetOwner(null));
        teardown.Finish();

        void DisposeBase() => base.Dispose();
    }

    // HSMAP.PAS:76
    public override ControlStyles GetControlStyle() => base.GetControlStyle() | EngineServices.Reserved2;

    // HSMAP.PAS:240
    // The hex sprite set of a full load reports its progress to the load's handler, as the original
    // ReadWrite passes Stream.ProgressHandler. Everything else follows the original ReadWrite.
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        if (persister.Loading && persister.Preview)
        {
            Status |= HexSpriteMapStatuses.PreviewMode;
        }

        // The original leaves the file name out of a text stream. Under the translate stream's mode
        // (read, text only) it still initializes the hexagon sprite set of the name the map holds.
        bool translating = persister.Translating();
        if (!translating)
        {
            _hssFileName = persister.String("HssFileName", value: _hssFileName);
        }

        if (!persister.Preview && (persister.Loading || translating) && !IsEmpty(_hssFileName))
        {
            GameEngine engine = persister.Engine();
            engine.InitializeHexSpriteSet(engine.StartupDirectory + _hssFileName, progress: persister.Progress());
        }

        Version = persister.UnsignedByte(name: "Version", value: Version);
        ViewPixelX = persister.Int32("ViewPixelX", value: ViewPixelX);
        ViewPixelY = persister.Int32("ViewPixelY", value: ViewPixelY);
        ViewMapLevel = persister.Int32("ViewMapLevel", value: ViewMapLevel);
    }

    // HSMAP.PAS:261
    public override void MainPersist(IPersister persister)
    {
        base.MainPersist(persister);
        if (!Status.Contains(HexSpriteMapStatuses.PreviewMode) && persister.Loading)
        {
            MapContainer.Loaded();
        }
    }

    // The original's node children are the selection, the four visibility lists and the timer at
    // slots 0 to 5, so the map container a map creates stores at slot 6. The timer is gone, and
    // every child after the visibility lists stores one slot past its index, so the document's
    // slot and the original image's id stay as they were and the live list holds no placeholder.
    private const int RetiredTimerSlot = 5;

    public override void PersistChildren(IPersister persister) => persister.Children("Children", children: new ChildSlots(this));

    // The child collection of a map: NodeChildren with the slot table above.
    private sealed class ChildSlots(GameMap map) : IChildCollection
    {
        private readonly NodeChildren _children = new(map);

        public int Count => _children.Count;

        public IPersistable? Get(int index) => _children.Get(index);

        public bool IsStored(int index) => _children.IsStored(index);

        public int Slot(int index) => index < RetiredTimerSlot ? index : index + 1;

        public bool KeepIndex => _children.KeepIndex;

        public void Attach(IPersistable child) => _children.Attach(child);

        public void Place(int slot, IPersistable child) => _children.Place(slot > RetiredTimerSlot ? slot - 1 : slot, child);
    }

    // HSMAP.PAS:81
    public override void Clear()
    {
        StaticVisibleHexSprite?.QuickClear();
        DynamicVisibleHexSprite?.QuickClear();
        Selection?.QuickClear();
        base.Clear();
        MapContainer = null;
        if (StaticVisibleHexSprite is not null && DynamicVisibleHexSprite is not null)
        {
            ClearViewPort();
        }
    }

    // HSMAP.PAS:189. The map takes its engine before the nodes below it and resets its mouse
    // after them.
    public virtual NodeWalk AttachToEngineBeforeChildren(GameEngine engine)
    {
        Engine = engine;
        return NodeWalk.Continue;
    }

    // HSMAP.PAS:189
    public virtual void AttachToEngineAfterChildren(GameEngine engine) => Mouse.Reset();

    // HSMAP.PAS makes the engine mouse. AoWHSMap.PAS:396 makes the game mouse.
    public virtual GameMapMouse CreateMouse() => new();

    // HSMAP.PAS:236
    public virtual void NotifyProgress(in MapProgress progress)
    {
    }

    // HSMAP.PAS:269
    public virtual void InitializeNewMap()
    {
    }

    // HSMAP.PAS:141, then AoWHSMap.PAS:440.
    public virtual void TriggerTerrainChangedEvent(in Rect R, int L)
    {
        TerrainChangedNotification.TerrainChangedInfo info = default;
        info.Rectangle = R;
        info.Level = L;
        MapLevel mapLevel = MapContainer.GetMapLevel(L);
        info.MapLevel = mapLevel;
        EventHandler<TerrainChangedEventArgs>? handlers = TerrainChanged;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(TerrainChanged));
        handlers?.Invoke(this, e: new TerrainChangedEventArgs(info));

        if (MapChangedLockCount == 0)
        {
            TriggerMapChangedEvent(R, L);
        }
    }

    // HSMAP.PAS:705
    public virtual void DrawStaticHexSprite(ref readonly LockedSurface lockedSurface)
    {
        if (StaticSceneInvalid)
        {
            throw new InvalidOperationException("Static scene is invalid, call UpdateStaticScene!");
        }

        for (int i = StaticVisibleHexSprite.StoredCount - 1; i >= 0; i--)
        {
            ShowOneSprite(StaticVisibleHexSprite[i], in lockedSurface);
        }
    }

    // HSMAP.PAS:725
    public virtual void DrawDynamicHexSprite(ref readonly LockedSurface lockedSurface)
    {
        if (DynamicSceneInvalid)
        {
            throw new InvalidOperationException("Dynamic scene is invalid, call UpdateDynamicScene!");
        }

        for (int i = DynamicVisibleHexSprite.StoredCount - 1; i >= 0; i--)
        {
            ShowOneSprite(DynamicVisibleHexSprite[i], in lockedSurface);
        }
    }

    // One sprite that throws is left out. The later sprites of that scene still draw.
    private void ShowOneSprite(HexSprite sprite, ref readonly LockedSurface lockedSurface)
    {
        try
        {
            sprite.Show(ViewPixelX, ViewPixelY, lockedSurface);
        }
        catch (Exception error)
        {
            if (!DrawFault.Record(error, itemKind: sprite.GetType().Name))
            {
                throw;
            }
        }
    }

    // HSMAP.PAS:715
    public virtual void DrawStaticExtras(ref readonly LockedSurface lockedSurface)
    {
    }

    // HSMAP.PAS:735
    public virtual void DrawDynamicExtras(ref readonly LockedSurface lockedSurface)
    {
    }

    // HSMAP.PAS:273
    public virtual void FillLevelWithResource(int L, MapObjectResource resource)
    {
        for (int y = 0, last = MapContainer.Height - 1; y <= last; y++)
        {
            for (int x = 0, lastX = MapContainer.Width - 1; x <= lastX; x++)
            {
                _ = resource.PlaceResourceUser(this, x.TruncateToSByte(), y.TruncateToSByte(), L.TruncateToSByte());
            }
        }
    }

    // HSMAP.PAS:96
    public virtual bool AddMapLevel() => MapContainer.AddLevel(65_794);

    // HSMAP.PAS:101
    public virtual void Activate()
    {
        if (Status.Contains(HexSpriteMapStatuses.Activated))
        {
            throw new InvalidOperationException("HSMap already activated");
        }

        Status |= HexSpriteMapStatuses.Activated;
    }

    // HSMAP.PAS:108
    public virtual void Deactivate()
    {
        if (!Status.Contains(HexSpriteMapStatuses.Activated))
        {
            throw new InvalidOperationException("HSMap wasn't activated");
        }

        Status &= ~HexSpriteMapStatuses.Activated;
    }

    // HSMAP.PAS:128
    // { Tests OnCenterView instead of OnViewLevel (original slip). }
    public virtual void ViewLevel(int hexLevel)
    {
        if (_centerView is not null && hexLevel < MapContainer.LevelCount)
        {
            // The viewer sets this handler with the one that the test asks for, and clears both.
            _viewLevel!(hexLevel);
        }
    }

    // HSMAP.PAS:115
    public virtual void CenterViewTo(int hexX, int hexY, int hexLevel) => _centerView?.Invoke(hexX, hexY, hexLevel);

    // HSMAP.PAS:121
    public virtual void ChangeViewTo(int pixelX, int pixelY, int mapLevel) => _changeView?.Invoke(pixelX, pixelY, mapLevel);

    // HSMAP.PAS:579
    public virtual void GetViewCenter(out int hexX, out int hexY, out int hexLevel)
    {
        HexGeometry.PixelToHex(ViewPixelX + (ViewWidth >>> 1), vertical: ViewPixelY + (ViewHeight >>> 1), out hexX, out hexY);
        hexLevel = ViewMapLevel;
    }

    // HSMAP.PAS:134
    public virtual void MakeVisible(int hexX, int hexY, int hexLevel, int radius)
    {
        if (ViewMapLevel != hexLevel || hexX - radius < ViewHexX || hexX + radius >= ViewHexX + ViewWidthHex || hexY - radius < ViewHexY || hexY + radius >= ViewHexY + ViewHeightHex)
        {
            CenterViewTo(hexX, hexY, hexLevel);
        }
    }

    // HSMAP.PAS:543
    public virtual bool CreateNewMap(NewHexSpriteMapSettings settings)
    {
        Clear();
        try
        {
            SetHssFileName(settings.HssFileName);
            // The engine activates a map before anything creates its levels.
            Engine!.InitializeHexSpriteSet(settings.HssFileName, progress: null);
            MapContainer = Engine.CreateEngineObject<MapContainer>(settings.MapContainerClassId, owner: this);
            Engine.ActivateEngineObject(MapContainer);
            MapContainer.New(settings);
            InitializeNewMap();
            Activate();
        }
        catch
        {
            Clear();
            throw;
        }

        return true;
    }

    // The rectangle that ChangeTerrain, ChangeTerrainEx and ClearTerrain report as changed. The original
    // clips its right edge into Left, so a change at the right edge of the map reports no hex of the map
    // (deviations.md section 128).
    private static Rect ChangedRectangle(MapLevel mapLevel, int x, int y, int radius)
    {
        int right = x + radius + 1;
        bool clipsIntoLeft = right > mapLevel.Width && GateSwitches.EmulateOriginalBugs;
        return new Rect(
            clipsIntoLeft ? mapLevel.Width : Math.Max(x - radius, val2: 0),
            Math.Max(y - radius, val2: 0),
            clipsIntoLeft ? right : Math.Min(right, val2: mapLevel.Width),
            Math.Min(y + radius + 1, val2: mapLevel.Height));
    }

    // HSMAP.PAS:284
    public virtual int ChangeTerrain(EngineObject? mapObject, int X, int Y, int L, int radius, int terrainType)
    {
        // The terrain is -1 (no terrain) or 0 to 15, checked here before the lock or any field changes.
        ArgumentOutOfRangeException.ThrowIfLessThan(terrainType, other: -1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(terrainType, other: 15);
        List<sbyte> list = [];
        MapLevel mapLevel = MapContainer.GetMapLevel(L);
        // A throw between the walks leaves changed hexes, so it reports them.
        bool isChanged = true;
        using HeldLock terrainLock = LockTerrainChangedEvent(mapLevel, X, Y, L: L, radius: radius, isChanged: () => isChanged);
        // The sprites of the hexes before this number have the new terrain. A finished change leaves no hex to restore.
        int unchangedHexNumber = 0;
        using HeldLock newTerrain = new("terrain of the fields", release: () => RestoreTerrain(mapLevel, X, Y, radius: radius, firstHexNumber: unchangedHexNumber, restore: (field, hexNumber) =>
        {
            // A rejected hex has its old terrain already.
            if (hexNumber < list.Count && list[hexNumber] != -127)
            {
                field.SetTerrain(TerrainType.FromOriginal(list[hexNumber]));
            }
        }));
        int count = 0;
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, X, Y, radius: 0);
        MapField mapField;
        while (walk.Radius <= radius)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                mapField = mapLevel.GetField(walk.X, walk.Y);
                // HSMAP.PAS:304 keeps the stored number, -1 on a field with no terrain.
                // A hex number past the stored cells grows the list and the gap stays 0, as TShortIntList.Put does.
                list.SetGrowing(walk.HexNumber, value: mapField.TerrainNumber, fill: (sbyte)0);
                mapField.SetTerrain(TerrainType.FromOriginal((sbyte)terrainType));
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        HexNumberWalkData.InitializeHexNumberWalk(out walk, X, Y, radius: 0);
        while (walk.Radius <= radius)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                mapField = mapLevel.GetField(walk.X, walk.Y);
                if (!mapField.CanChangeTerrain(mapObject))
                {
                    mapField.SetTerrain(TerrainType.FromOriginal(list[walk.HexNumber]));
                    // The first walk stored this slot, so the rejected mark uses the indexer.
                    list[walk.HexNumber] = -127;
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        HexNumberWalkData.InitializeHexNumberWalk(out walk, X, Y, radius: 0);
        while (walk.Radius <= radius)
        {
            // An out-of-map hex was never stored. The default 0 is not the rejected sentinel, so the bounds test still rejects the hex, as TShortIntList.Get does.
            if (list.ItemOrDefault(walk.HexNumber, defaultValue: (sbyte)0) != -127 && walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                mapLevel.GetField(walk.X, walk.Y).SetTerrain(TerrainType.FromOriginal((sbyte)terrainType));
                unchangedHexNumber = walk.HexNumber + 1;
                mapLevel.GetField(walk.X, walk.Y).TerrainChanged();
                count += 1;
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        isChanged = count != 0;
        newTerrain.KeepRaised();
        return count;
    }

    // HSMAP.PAS:357
    public virtual int ChangeTerrain(EngineObject? mapObject, int X, int Y, int L, int radius, ChangeTerrainProc changeTerrainProc, TerrainChangedProc? terrainChangedProc)
    {
        if (changeTerrainProc is not null)
        {
            List<sbyte> orgList = [];
            List<sbyte> newList = [];
            BitList changed = [];
            MapLevel mapLevel = MapContainer.GetMapLevel(L);
            int count = 0;
            // Every callback answers first, and each answer is checked against the contract of
            // ChangeTerrainProc before the lock is taken or any field changes. A callback reads its own field
            // only, so asking all of them before the fields change keeps their answers.
            HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, X, Y, radius: 0);
            MapField mapField;
            while (walk.Radius <= radius)
            {
                if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
                {
                    mapField = mapLevel.GetField(walk.X, walk.Y);
                    // HSMAP.PAS:384 keeps the stored number, -1 on a field with no terrain.
                    sbyte terrainType = mapField.TerrainNumber;
                    sbyte overlayType = mapField.OverlayType.ToOriginal();
                    // The terrain byte of a hex can sit past the end, and the gap stays 0, as TShortIntList.Put does.
                    orgList.SetGrowing(walk.HexNumber * 2, value: terrainType, fill: (sbyte)0);
                    // The overlay byte is the next slot, and a gap stays 0, as TShortIntList.Put does.
                    orgList.SetGrowing((walk.HexNumber * 2) + 1, value: overlayType, fill: (sbyte)0);
                    changeTerrainProc(mapField, ref terrainType, overlayType);
                    if (terrainType is < -1 or > 15)
                    {
                        throw new InvalidOperationException($"A terrain change callback answered terrain {terrainType}, outside -1 to 15.");
                    }

                    // The new terrain byte grows the same way, and the gap stays 0, as TShortIntList.Put does.
                    newList.SetGrowing(walk.HexNumber * 2, value: terrainType, fill: (sbyte)0);
                    // The new overlay byte is the next slot, and a gap stays 0, as TShortIntList.Put does.
                    newList.SetGrowing((walk.HexNumber * 2) + 1, value: overlayType, fill: (sbyte)0);
                }

                HexNumberWalkData.WalkToNextHexNumber(ref walk);
            }

            // A throw between the walks leaves changed hexes, so it reports them.
            bool isChanged = true;
            using HeldLock terrainLock = LockTerrainChangedEvent(mapLevel, X, Y, L: L, radius: radius, isChanged: () => isChanged);
            int unchangedHexNumber = 0;
            using HeldLock newTerrain = new("terrain of the fields", release: () => RestoreTerrain(mapLevel, X, Y, radius: radius, firstHexNumber: unchangedHexNumber, restore: (field, hexNumber) =>
            {
                field.SetTerrain(TerrainType.FromOriginal(orgList[hexNumber * 2]));
                field.OverlayType = OverlayType.FromOriginal(orgList[(hexNumber * 2) + 1]);
            }));
            HexNumberWalkData.InitializeHexNumberWalk(out walk, X, Y, radius: 0);
            while (walk.Radius <= radius)
            {
                if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
                {
                    mapField = mapLevel.GetField(walk.X, walk.Y);
                    mapField.SetTerrain(TerrainType.FromOriginal(newList[walk.HexNumber * 2]));
                    mapField.OverlayType = OverlayType.FromOriginal(newList[(walk.HexNumber * 2) + 1]);
                }

                HexNumberWalkData.WalkToNextHexNumber(ref walk);
            }

            HexNumberWalkData.InitializeHexNumberWalk(out walk, X, Y, radius: 0);
            while (walk.Radius <= radius)
            {
                if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
                {
                    mapField = mapLevel.GetField(walk.X, walk.Y);
                    if (!mapField.CanChangeTerrain(mapObject))
                    {
                        mapField.SetTerrain(TerrainType.FromOriginal(orgList[walk.HexNumber * 2]));
                        mapField.OverlayType = OverlayType.FromOriginal(orgList[(walk.HexNumber * 2) + 1]);
                        changed[walk.HexNumber] = false;
                    }
                    else
                    {
                        changed[walk.HexNumber] = true;
                    }
                }

                HexNumberWalkData.WalkToNextHexNumber(ref walk);
            }

            HexNumberWalkData.InitializeHexNumberWalk(out walk, X, Y, radius: 0);
            while (walk.Radius <= radius)
            {
                if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
                {
                    if (changed[walk.HexNumber])
                    {
                        int item = newList[walk.HexNumber * 2];
                        mapLevel.GetField(walk.X, walk.Y).SetTerrain(TerrainType.FromOriginal((sbyte)item));
                        int newListItem = newList[(walk.HexNumber * 2) + 1];
                        mapLevel.GetField(walk.X, walk.Y).OverlayType = OverlayType.FromOriginal((sbyte)newListItem);
                        unchangedHexNumber = walk.HexNumber + 1;
                        mapLevel.GetField(walk.X, walk.Y).TerrainChanged();
                        count += 1;
                    }

                    terrainChangedProc?.Invoke(originalOverlayType: orgList[(walk.HexNumber * 2) + 1], originalTerrainType: orgList[walk.HexNumber * 2], mapField: mapLevel.GetField(walk.X, walk.Y));
                }

                HexNumberWalkData.WalkToNextHexNumber(ref walk);
            }

            isChanged = count != 0;
            newTerrain.KeepRaised();
            return count;
        }
        else
        {
            return 0;
        }
    }

    // AoWHSMap.PAS:810 shows the explored fields only.
    public virtual void UpdateStaticScene()
    {
        if (ExplorationEnabled && SeatedPlayer is not null && !Status.Contains(HexSpriteMapStatuses.Editting))
        {
            ResetVisibleStaticHexSprite();
            int maxX = ViewHexX + ViewWidthHex - 1;
            int maxY = ViewHexY + ViewHeightHex - 1;
            MapLevel level = MapContainer.GetMapLevel(ViewMapLevel);
            for (int x = ViewHexX; x <= maxX; x++)
            {
                for (int y = maxY, last = ViewHexY; y >= last; y--)
                {
                    MapField field = level.GetField(x, y);
                    if (field.GetExplored(SeatedPlayer))
                    {
                        field.CopyStaticVisibleHexSprite(StaticVisibleHexSprite);
                    }
                }
            }

            StaticVisibleHexSprite.Sort();
            StaticSceneInvalid = false;
        }
        else
        {
            UpdateWholeStaticScene();
        }
    }

    // HSMAP.PAS:669 shows every field of the view, explored or not.
    private void UpdateWholeStaticScene()
    {
        ResetVisibleStaticHexSprite();
        int maxX = ViewHexX + ViewWidthHex - 1;
        int maxY = ViewHexY + ViewHeightHex - 1;
        MapLevel mapLevel = MapContainer.GetMapLevel(ViewMapLevel);
        for (int x = ViewHexX; x <= maxX; x++)
        {
            for (int y = maxY, last = ViewHexY; y >= last; y--)
            {
                mapLevel.GetField(x, y).CopyStaticVisibleHexSprite(StaticVisibleHexSprite);
            }
        }

        for (int x = 0, last = StaticFixedVisibleHexSprite.StoredCount - 1; x <= last; x++)
        {
            StaticFixedVisibleHexSprite[x].MakeVisible(StaticVisibleHexSprite);
        }

        StaticVisibleHexSprite.Sort();
        StaticSceneInvalid = false;
    }

    // AoWHSMap.PAS:833 shows the explored fields only.
    public virtual void UpdateDynamicScene()
    {
        if (ExplorationEnabled && !Status.Contains(HexSpriteMapStatuses.Editting))
        {
            ResetVisibleDynamicHexSprite();
            int maxX = ViewHexX + ViewWidthHex - 1;
            int maxY = ViewHexY + ViewHeightHex - 1;
            MapLevel level = MapContainer.GetMapLevel(ViewMapLevel);
            if (SeatedPlayer is not null)
            {
                for (int x = ViewHexX; x <= maxX; x++)
                {
                    for (int y = maxY, last = ViewHexY; y >= last; y--)
                    {
                        MapField field = level.GetField(x, y);
                        if (field.GetExplored(SeatedPlayer))
                        {
                            field.CopyDynamicVisibleHexSprite(DynamicVisibleHexSprite);
                        }
                    }
                }

                for (int x = 0, last = DynamicFixedVisibleHexSprite.Count - 1; x <= last; x++)
                {
                    DynamicFixedVisibleHexSprite[x].MakeVisible(DynamicVisibleHexSprite);
                }

                DynamicVisibleHexSprite.Sort();
            }

            DynamicSceneInvalid = false;
        }
        else
        {
            UpdateWholeDynamicScene();
        }
    }

    // HSMAP.PAS:687 shows every field of the view, explored or not.
    private void UpdateWholeDynamicScene()
    {
        ResetVisibleDynamicHexSprite();
        int maxX = ViewHexX + ViewWidthHex - 1;
        int maxY = ViewHexY + ViewHeightHex - 1;
        MapLevel mapLevel = MapContainer.GetMapLevel(ViewMapLevel);
        for (int x = ViewHexX; x <= maxX; x++)
        {
            for (int y = maxY, last = ViewHexY; y >= last; y--)
            {
                mapLevel.GetField(x, y).CopyDynamicVisibleHexSprite(DynamicVisibleHexSprite);
            }
        }

        for (int x = 0, last = DynamicFixedVisibleHexSprite.StoredCount - 1; x <= last; x++)
        {
            DynamicFixedVisibleHexSprite[x].MakeVisible(DynamicVisibleHexSprite);
        }

        DynamicVisibleHexSprite.Sort();
        DynamicSceneInvalid = false;
    }

    // HSMAP.PAS:719
    public virtual void DrawStaticScene(ref readonly LockedSurface lockedSurface)
    {
        DrawStaticHexSprite(in lockedSurface);
        DrawStaticExtras(in lockedSurface);
    }

    // HSMAP.PAS:739
    public virtual void DrawDynamicScene(ref LockedSurface lockedSurface)
    {
        DrawDynamicHexSprite(in lockedSurface);
        DrawDynamicExtras(in lockedSurface);
    }

    // HSMAP.PAS:752, then AoWHSMap.PAS:861.
    public virtual void NewFrame()
    {
        Frame += 1;
        if (Frame > 1_048_575)
        {
            Frame = 0;
        }

        NewFrameEventsStore.Raise(this, e: EventArgs.Empty);

        UpdateShowMessage();
        if (_hexSelectorVisible)
        {
            UpdateHexSelector();
        }
    }

    // HSMAP.PAS:91
    public void RemoveMapLevel(int index) => MapContainer.RemoveLevel(index);

    // HSMAP.PAS:151
    public void NotifyTerrainChanged(in Rect R, int L)
    {
        if (_terrainChangedLockCounter == 0)
        {
            TriggerTerrainChangedEvent(R, L);
        }
    }

    // HSMAP.PAS:157
    public void TerrainChangedRadius(int X, int Y, int L, int radius)
    {
        Rect r = default;
        MapLevel mapLevel = MapContainer.GetMapLevel(L);
        r.Left = X - radius;
        if (r.Left < 0)
        {
            r.Left = 0;
        }

        r.Right = X + radius + 1;
        if (r.Right > mapLevel.Width)
        {
            r.Right = mapLevel.Width;
        }

        r.Top = Y - radius;
        if (r.Top < 0)
        {
            r.Top = 0;
        }

        r.Bottom = Y + radius + 1;
        if (r.Bottom > mapLevel.Height)
        {
            r.Bottom = mapLevel.Height;
        }

        NotifyTerrainChanged(r, L);
    }

    // HSMAP.PAS:178
    private void LockTerrainChangedEvent() => _terrainChangedLockCounter += 1;

    // The holder gives the count back and reports the hexes in the radius as changed.
    private HeldLock LockTerrainChangedEvent(MapLevel mapLevel, int x, int y, int L, int radius, Func<bool> isChanged)
    {
        LockTerrainChangedEvent();
        return new HeldLock("terrain change", release: () =>
        {
            UnlockTerrainChangedEvent();
            if (isChanged())
            {
                NotifyTerrainChanged(ChangedRectangle(mapLevel, x, y, radius), L: L.TruncateToSByte());
            }
        });
    }

    // HSMAP.PAS:183
    private void UnlockTerrainChangedEvent()
    {
        if (_terrainChangedLockCounter == 0)
        {
            Assert(false, message: "Invalid TerrainChangedLockCounter", file: "D:\\GEngine\\HSENGINE\\inc\\HSMAP.PAS", line: 5989);
        }

        _terrainChangedLockCounter -= 1;
    }

    // HSMAP.PAS:198
    public void SetModified() => Status |= HexSpriteMapStatuses.Modified;

    // HSMAP.PAS:203
    public void ResetModified() => Status &= ~HexSpriteMapStatuses.Modified;

    // A tree write clears the flag while it builds the document. A save that then fails puts the flag back.
    internal void RestoreModified(bool modified)
    {
        if (modified)
        {
            SetModified();
        }
        else
        {
            ResetModified();
        }
    }

    // HSMAP.PAS:208
    public int MaxPixelX
    {
        get
        {
            HexGeometry.HexToPixel(MapContainer.Width - 1, MapContainer.Height - 1, out int x, out _);

            x += 40;
            return x;
        }
    }

    // HSMAP.PAS:218
    public int MaxPixelY
    {
        get
        {
            int y;
            if (MapContainer.Height > 1)
            {
                HexGeometry.HexToPixel(1, MapContainer.Height - 1, out _, out y);
            }
            else
            {
                HexGeometry.HexToPixel(0, MapContainer.Height - 1, out _, out y);
            }

            y += 32;
            return y;
        }
    }

    // HSMAP.PAS:231
    public void SetHssFileName(string fileName)
    {
        string expandFileName = ExpandFileName(fileName);
        // The engine activates a map before anything names its set.
        _hssFileName = RtlHost.Files.ExtractRelativePath(Engine!.StartupDirectory, destination: expandFileName);
    }

    // HSMAP.PAS:459
    public void ClearTerrain(int X, int Y, int L, int radius, int terrainType)
    {
        MapLevel mapLevel = MapContainer.GetMapLevel(L);
        using HeldLock terrainLock = LockTerrainChangedEvent(mapLevel, X, Y, L: L, radius: radius, isChanged: static () => true);
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, X, Y, radius: 0);
        while (walk.Radius <= radius)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                mapLevel.GetField(walk.X, walk.Y).Visit<IClearableSprite>(static (sprite, visit) => sprite.ClearTerrain(visit));
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        if (terrainType != -1)
        {
            _ = ChangeTerrain(null, X, Y, L, radius, terrainType);
        }
    }

    // HSMAP.PAS:561
    public bool PlaceHex(HexSprite hexSprite, int hexX, int hexY, int L)
    {
        HexGeometry.HexToPixel(hexX, hexY, out int pixelX, out int pixelY);
        return hexSprite.MainPlace(MapContainer, pixelX, pixelY, L);
    }

    // HSMAP.PAS:569
    public bool Place(HexSprite hexSprite, int pixelX, int pixelY, int L) => hexSprite.MainPlace(MapContainer, pixelX, pixelY, L);

    // HSMAP.PAS:574
    public void Remove(HexSprite hexSprite) => hexSprite.MainRemove();

    // HSMAP.PAS:585
    public bool SetViewPort(int pixelX, int pixelY, int mapLevel, int width, int height)
    {
        if (pixelX != ViewPixelX || pixelY != ViewPixelY || mapLevel != ViewMapLevel || width != ViewWidth || height != ViewHeight)
        {
            ClearViewPort();
            ViewMapLevel = mapLevel;
            ViewPixelX = pixelX;
            ViewWidth = width;
            ViewPixelY = pixelY;
            ViewHeight = height;
            HexGeometry.PixelToHex(ViewPixelX - 8, vertical: ViewPixelY - 16, out int x1, out int y1);
            HexGeometry.PixelToHex(ViewPixelX + width - 1 + 8, vertical: ViewPixelY + height - 1 + 16, out int x2, out int y2);
            if (x2 >= MapContainer.Width)
            {
                x2 = MapContainer.Width - 1;
            }

            if (y2 >= MapContainer.Height)
            {
                y2 = MapContainer.Height - 1;
            }

            if (x1 < 0)
            {
                x1 = 0;
            }

            if (y1 < 0)
            {
                y1 = 0;
            }

            ViewWidthHex = x2 - x1 + 1;
            ViewHeightHex = y2 - y1 + 1;
            ViewHexX = x1;
            ViewHexY = y1;
            EventHandler? handlers = ViewPortChanged;
            EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(ViewPortChanged));
            handlers?.Invoke(this, e: EventArgs.Empty);
        }
        else
        {
            return false;
        }

        return true;
    }

    // HSMAP.PAS:619
    public void ClearViewPort()
    {
        ResetVisibleStaticHexSprite();
        ResetVisibleDynamicHexSprite();
        StaticSceneInvalid = true;
        DynamicSceneInvalid = true;
        ViewPixelX = -1;
        ViewPixelY = -1;
        ViewMapLevel = -1;
        ViewWidth = 0;
        ViewHeight = 0;
    }

    // HSMAP.PAS:633
    // { Viewing accepts one row below the view port, InvalidateStaticScene does not. }
    public bool Viewing(int hexX, int hexY, int hexLevel) => hexX >= ViewHexX && hexX < ViewHexX + ViewWidthHex && hexY >= ViewHexY && hexY <= ViewHexY + ViewHeightHex && hexLevel == ViewMapLevel;

    // HSMAP.PAS:640
    // { The message names ResetVisibleDynamicHS (original slip). }
    public void ResetVisibleStaticHexSprite()
    {
        try
        {
            for (int i = StaticVisibleHexSprite.StoredCount - 1; i >= 0; i--)
            {
                StaticVisibleHexSprite[i].Visible = false;
            }

            StaticVisibleHexSprite.QuickClear();
            StaticVisibleHexSprite.Sorted = false;
        }
        catch (Exception error)
        {
            const string text = "Exception during ResetVisibleDynamicHS";
            HostLog.CaughtFailure(RtlHost.Logger, error: error, text: text);
            throw new InvalidOperationException(text);
        }
    }

    // HSMAP.PAS:654
    public void ResetVisibleDynamicHexSprite()
    {
        for (int i = DynamicVisibleHexSprite.StoredCount - 1; i >= 0; i--)
        {
            try
            {
                DynamicVisibleHexSprite[i].Visible = false;
            }
            catch (Exception error)
            {
                const string fallback = "Exception during ResetVisibleDynamicHS";
                string text;
                try
                {
                    text = $"Exception during ResetVisibleDynamicHS ({DynamicVisibleHexSprite.Items[i].Child.GetType().Name})";
                }
                catch (Exception formatError)
                {
                    HostLog.CaughtFailure(RtlHost.Logger, error: error, text: fallback);
                    HostLog.CaughtFailureAgain(RtlHost.Logger, error: formatError, text: fallback);
                    throw new InvalidOperationException(fallback);
                }

                HostLog.CaughtFailure(RtlHost.Logger, error: error, text: text);
                throw new InvalidOperationException(text);
            }
        }

        DynamicVisibleHexSprite.QuickClear();
        DynamicVisibleHexSprite.Sorted = false;
    }

    // HSMAP.PAS:745
    public void InvalidateStaticScene(int hexX, int hexY, int hexLevel) => StaticSceneInvalid = StaticSceneInvalid || (hexX >= ViewHexX && hexX < ViewHexX + ViewWidthHex && hexY >= ViewHexY && hexY < ViewHexY + ViewHeightHex && hexLevel == ViewMapLevel);

    public GameMapMouse Mouse { get; }
    // Created or loaded with the map. Null before that and after Dispose, for which a reader asks
    // MapContainerOrNull.
    [AllowNull]
    public MapContainer MapContainer { get => field!; internal set; }
    public MapContainer? MapContainerOrNull => MapContainer;
    public GameEngine? Engine { get; private set; }
    public HexSpriteSelection Selection { get; }
    public VisibilityList StaticVisibleHexSprite { get; }
    public VisibilityList DynamicVisibleHexSprite { get; }
    public VisibilityList StaticFixedVisibleHexSprite { get; }
    public VisibilityList DynamicFixedVisibleHexSprite { get; }
    public bool StaticSceneInvalid { get; set; }
    public bool DynamicSceneInvalid { get; protected set; }
    public int Version { get; private set; }
    public string HssFileName { get => _hssFileName; set => SetHssFileName(value); }
    public HexSpriteMapStatuses Status { get; set; }
    public int Frame { get; private set; }

    public string FileName { get; set; } = "";
    public int ViewPixelX { get; protected set; }
    public int ViewPixelY { get; protected set; }
    public int ViewMapLevel { get; protected set; }
    public int ViewWidth { get; private set; }
    public int ViewHeight { get; private set; }
    public int ViewHexX { get; private set; }
    public int ViewHexY { get; private set; }
    public int ViewWidthHex { get; private set; }
    public int ViewHeightHex { get; private set; }

    public PlayerId? CurrentPlayer { get; set; } = PlayerId.Independent;

    public PlayerId? SeatedPlayer { get; set; } = PlayerId.Independent;

    public event EventHandler<ShowMessageEventArgs>? ShowingMessage;

    private string _messageText = "";
    private int _messageFrame;

    public int FPS { get; private set; }
    public int MapChangedLockCount { get; private set; }

    public event EventHandler<MapChangedEventArgs>? MapChanged;

    public event EventHandler<MapChangedEventArgs>? ScannerIconsChanged;

    private int _scannerIconsChangedLockCount;

    public bool FogEnabled { get; protected set; }
    public bool ExplorationEnabled { get; set; }

    public bool ShowGrid { get; set; }

    private readonly CustomFixedVisibleHexSprite _backHexSelector;
    private readonly CustomFixedVisibleHexSprite _frontHexSelector;
    private int _selectorX;
    private int _selectorY;
    private bool _hexSelectorVisible;

    // AoWHSMap.PAS:759
    public virtual void ShowBackHexSelector(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        if (_selectorX != -1 && _selectorY != -1 && GetEngine().StrategicMap.Mouse.Capture == GetEngine().StrategicMap.SelectedArmy)
        {
            HexGeometry.HexToPixel(_selectorX, _selectorY, out int pixelX, out int pixelY);
            pixelX = pixelX - pixelXSurface - 8;
            pixelY = pixelY - pixelYSurface - 32 + 2;
            ImageDraw.Required(GetEngine().GamePack.GeneralImages, index: 7).Show(pixelX, pixelY, lockedSurface);
        }
    }

    // AoWHSMap.PAS:772
    public virtual void ShowFrontHexSelector(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        if (_selectorX != -1 && _selectorY != -1 && GetEngine().StrategicMap.Mouse.Capture == GetEngine().StrategicMap.SelectedArmy)
        {
            HexGeometry.HexToPixel(_selectorX, _selectorY, out int pixelX, out int pixelY);
            pixelX = pixelX - pixelXSurface - 8;
            pixelY = pixelY - pixelYSurface - 32 + 2;
            ImageDraw.Required(GetEngine().GamePack.GeneralImages, index: 6).Show(pixelX, pixelY, lockedSurface);
        }
    }

    // AoWHSMap.PAS:785
    public virtual void UpdateHexSelector()
    {
        if (_hexSelectorVisible)
        {
            _selectorX = Mouse.HexX.TruncateToSByte();
            _selectorY = Mouse.HexY.TruncateToSByte();
            if (_selectorX != -1 && _selectorY != -1)
            {
                HexGeometry.HexToPixel(_selectorX, _selectorY, out int pixelX, out int pixelY);
                HexSprite? hexSprite = MapContainer.GetField(_selectorX, _selectorY, ViewMapLevel).GetMaxLevelNoneTransparentHexSprite();
                if (hexSprite is not null)
                {
                    if (hexSprite.GetShowPriority() > 1_744_830_464)
                    {
                        int showPriority = hexSprite.GetShowPriority();
                        _frontHexSelector.ShowPriority = showPriority + 100;
                    }
                    else
                    {
                        _frontHexSelector.ShowPriority = 1_744_830_464 + ((pixelY + 32 + 32) << 13) + pixelX;
                    }
                }
                else
                {
                    _frontHexSelector.ShowPriority = 1_744_830_464 + ((pixelY + 32 + 32) << 13) + pixelX;
                }

                _backHexSelector.ShowPriority = 1_744_830_464 + ((pixelY + 32 - 8) << 13) + pixelX;
            }
        }
        else
        {
            _selectorX = -1;
        }
    }

    // AoWHSMap.PAS:590
    public virtual void SetSeatedPlayer(PlayerId? player) => SeatedPlayer = player;

    // AoWHSMap.PAS:594
    public virtual void SetCurrentPlayer(PlayerId? player) => CurrentPlayer = player;

    // AoWHSMap.PAS:401
    public virtual void SetFogEnabled(bool value)
    {
        if (value != FogEnabled)
        {
            FogEnabled = value;
            InvalidateMap();
        }
    }

    // AoWHSMap.PAS:410
    public virtual void SetExplorationEnabled(bool value)
    {
        if (value != ExplorationEnabled)
        {
            ExplorationEnabled = value;
            StaticSceneInvalid = true;
            InvalidateMap();
        }
    }

    // AoWHSMap.PAS:871
    public virtual void DropHeroItem(Hero hero, Item item)
    {
        MapCoordinate coordinate30 = hero.GetLocation();
        int x = coordinate30.X;
        int y = coordinate30.Y;
        int l = coordinate30.MapLevel;
        _ = item.PlaceOnMap(this, (sbyte)x, (sbyte)y, (sbyte)l);
    }

    // AoWHSMap.PAS:878
    public virtual ItemList? GetHeroItemsOnGround(Hero hero)
    {
        MapCoordinate coordinate31 = hero.GetLocation();
        int x = coordinate31.X;
        int y = coordinate31.Y;
        int l = coordinate31.MapLevel;
        if (x != -1)
        {
            ItemHexSprite? items = GetEngine().StrategicMap.MapContainer.GetField(x, y, l).FindOwnedChild<ItemHexSprite>(ItemHexSprite.ClassId);
            if (items is not null)
            {
                return items.Items;
            }
        }

        return null;
    }

    // AoWHSMap.PAS:578
    public virtual void ShowMessage(string text)
    {
        ShowMessageInfo info = default;
        if (!GetEngine().Registry.GetDebugMode() && !IsEmpty(text))
        {
            _ = AudioPlayback.PlaySample("SFX\\EVENTS\\INFO1.WAV");
        }

        info.Text = text;
        info.Color = Color.White;
        EventHandler<ShowMessageEventArgs>? handlers = ShowingMessage;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(ShowingMessage));
        handlers?.Invoke(this, e: new ShowMessageEventArgs(info));
        _messageText = text;
        _messageFrame = 128;
    }

    // AoWHSMap.PAS:566
    public virtual void ShowWarning(string text)
    {
        ShowMessageInfo info = default;
        if (!GetEngine().Registry.GetDebugMode() && !IsEmpty(text))
        {
            _ = AudioPlayback.PlaySample("SFX\\EVENTS\\INFO2.WAV");
        }

        info.Text = text;
        info.Color = Color.White;
        EventHandler<ShowMessageEventArgs>? handlers = ShowingMessage;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(ShowingMessage));
        handlers?.Invoke(this, e: new ShowMessageEventArgs(info));
        _messageText = text;
        _messageFrame = 160;
    }

    // AoWHSMap.PAS:420
    public void PlayCenterAnimation(int X, int Y, int L)
    {
        ImageSequenceAnimation animation = new(null) { Holder = CreationHolder() };
        animation.SetImageSequence(GetEngine().GamePack.ImageSequences.GetImageSequence(11));
        _ = PlaceHex(animation, X, Y, L);
        _ = AudioPlayback.PlaySample("SFX\\INT\\CENTER.WAV");
    }

    // AoWHSMap.PAS:430
    public HeldLock LockMapChangedEvent()
    {
        MapChangedLockCount += 1;
        return new HeldLock("map changed event", release: UnlockMapChangedEvent);
    }

    /// <summary>The holder gives the count back and reports the whole map as changed, after a failure too.</summary>
    public HeldLock LockMapChangedEventUntilRedraw()
    {
        MapChangedLockCount += 1;
        return new HeldLock("map changed event", release: () =>
        {
            UnlockMapChangedEvent();
            InvalidateMap();
        });
    }

    // AoWHSMap.PAS:435
    private void UnlockMapChangedEvent()
    {
        Assert(MapChangedLockCount != 0, message: "Invalid MapChanged Lock usage", file: "AoWHSMap.PAS", line: 437);
        MapChangedLockCount -= 1;
    }

    // AoWHSMap.PAS:445
    public void NotifyMapChanged(in Rect R, int L)
    {
        if (MapChangedLockCount == 0 && Status.Contains(HexSpriteMapStatuses.Activated))
        {
            TriggerTerrainChangedEvent(R, L: L.TruncateToSByte());
        }
    }

    // AoWHSMap.PAS:451
    public void MapChangedRadius(int X, int Y, int L, int radius)
    {
        Rect r = default;
        MapLevel level = MapContainer.GetMapLevel(L);
        r.Left = X - radius;
        if (r.Left < 0)
        {
            r.Left = 0;
        }

        r.Right = X + radius + 1;
        if (r.Right > level.Width)
        {
            r.Right = level.Width;
        }

        r.Top = Y - radius;
        if (r.Top < 0)
        {
            r.Top = 0;
        }

        r.Bottom = Y + radius + 1;
        if (r.Bottom > level.Height)
        {
            r.Bottom = level.Height;
        }

        NotifyTerrainChanged(r, L: L.TruncateToSByte());
    }

    // AoWHSMap.PAS:468
    public void InvalidateMap()
    {
        Rect r = default;
        r.Left = 0;
        r.Right = MapContainer.Width;
        r.Top = 0;
        r.Bottom = MapContainer.Height;
        for (int i = 0, last = MapContainer.LevelCount - 1; i <= last; i++)
        {
            NotifyMapChanged(r, L: i);
        }
    }

    // AoWHSMap.PAS:480
    public void TriggerMapChangedEvent(in Rect R, int L)
    {
        MapChangedInfo info = default;
        info.Bounds = R;
        info.Level = L;
        MapLevel mapLevel = MapContainer.GetMapLevel(L);
        info.MapLevel = mapLevel;
        EventHandler<MapChangedEventArgs>? handlers = MapChanged;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(MapChanged));
        handlers?.Invoke(this, e: new MapChangedEventArgs(info));
    }

    // AoWHSMap.PAS:490
    public void LockScannerIconsChangedEvent() => _scannerIconsChangedLockCount += 1;

    // AoWHSMap.PAS:495
    public void UnlockScannerIconsChangedEvent()
    {
        Assert(_scannerIconsChangedLockCount != 0, message: "Invalid ScannerIcons Lock usage", file: "AoWHSMap.PAS", line: 497);
        _scannerIconsChangedLockCount -= 1;
    }

    // AoWHSMap.PAS:500
    public void NotifyScannerIconsChanged(in Rect R, int L)
    {
        if (_scannerIconsChangedLockCount == 0 && ((HexSpriteMapStatuses.Activated | HexSpriteMapStatuses.Destroying) & Status) == HexSpriteMapStatuses.Activated)
        {
            TriggerScannerIconsChangedEvent(R, L);
        }
    }

    // AoWHSMap.PAS:506
    public void ScannerIconsChangedRadius(int hexX, int hexY, int hexLevel, int radius)
    {
        Rect r = default;
        MapLevel level = MapContainer.GetMapLevel(hexLevel);
        r.Left = hexX - radius;
        if (r.Left < 0)
        {
            r.Left = 0;
        }

        r.Right = hexX + radius + 1;
        if (r.Right > level.Width)
        {
            r.Right = level.Width;
        }

        r.Top = hexY - radius;
        if (r.Top < 0)
        {
            r.Top = 0;
        }

        r.Bottom = hexY + radius + 1;
        if (r.Bottom > level.Height)
        {
            r.Bottom = level.Height;
        }

        NotifyScannerIconsChanged(r, L: hexLevel);
    }

    // AoWHSMap.PAS:522
    public void InvalidateScannerIcons()
    {
        Rect r = default;
        r.Left = 0;
        r.Right = MapContainer.Width;
        r.Top = 0;
        r.Bottom = MapContainer.Height;
        for (int i = 0, last = MapContainer.LevelCount - 1; i <= last; i++)
        {
            NotifyScannerIconsChanged(r, L: i);
        }
    }

    // AoWHSMap.PAS:533
    public void TriggerScannerIconsChangedEvent(in Rect R, int L)
    {
        MapChangedInfo info = default;
        info.Bounds = R;
        info.Level = L;
        MapLevel mapLevel = MapContainer.GetMapLevel(L);
        info.MapLevel = mapLevel;
        EventHandler<MapChangedEventArgs>? handlers = ScannerIconsChanged;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(ScannerIconsChanged));
        handlers?.Invoke(this, e: new MapChangedEventArgs(info));
    }

    // AoWHSMap.PAS:542
    public void UpdateShowMessage()
    {
        ShowMessageInfo info = default;
        if (_messageFrame != 0)
        {
            _messageFrame = (_messageFrame - 1).TruncateToByte();
            if (((_messageFrame & 0b0001_0000) == 0 && (_messageFrame & 0xF) < 7) || ((_messageFrame & 0b0001_0000) == 0b0001_0000 && (_messageFrame & 0xF) < 11))
            {
                info.Text = _messageText;
                _messageFrame &= 0xF0;
                info.Color = (_messageFrame & 0b0001_0000) == 0 ? new Color(53, 53, 53) : Color.White;

                EventHandler<ShowMessageEventArgs>? handlers = ShowingMessage;
                EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(ShowingMessage));
                handlers?.Invoke(this, e: new ShowMessageEventArgs(info));
            }

            if (_messageFrame == 0)
            {
                info.Text = "";
                info.Color = Color.White;
                EventHandler<ShowMessageEventArgs>? handlers = ShowingMessage;
                EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(ShowingMessage));
                handlers?.Invoke(this, e: new ShowMessageEventArgs(info));
            }
        }
    }

    // AoWHSMap.PAS:598
    public bool FogArea(int X, int Y, int level, int range)
    {
        Assert(range <= 15, message: "Invalid Unfog Range", file: "AoWHSMap.PAS", line: 600);
        bool result = MapContainer.GetMapLevel(level).FogArea(X, Y, radius: range);
        if (result && MapChangedLockCount == 0 && FogEnabled)
        {
            MapChangedRadius(X, Y, L: level, radius: range);
        }

        return result;
    }

    // AoWHSMap.PAS:605
    public bool UnFogArea(int X, int Y, int level, int range)
    {
        Assert(range <= 15, message: "Invalid Unfog Range", file: "AoWHSMap.PAS", line: 607);
        bool result = MapContainer.GetMapLevel(level).UnFogArea(X, Y, radius: range);
        if (result && MapChangedLockCount == 0 && FogEnabled)
        {
            MapChangedRadius(X, Y, L: level, radius: range);
        }

        return result;
    }

    // AoWHSMap.PAS:612
    public bool ExploreArea(int X, int Y, int level, PlayerId? player, int range)
    {
        bool result;
        if (!Status.Contains(HexSpriteMapStatuses.Editting))
        {
            result = MapContainer.GetMapLevel(level).ExploreArea(X, Y, player, radius: range);
            if (result && MapChangedLockCount == 0 && FogEnabled)
            {
                MapChangedRadius(X, Y, L: level, radius: range);
            }
        }
        else
        {
            return false;
        }

        return result;
    }

    // AoWHSMap.PAS:622
    public FogExplorationChanges UnFogExploreArea(int X, int Y, int level, PlayerId? player, int range)
    {
        FogExplorationChanges result = default;
        int radius = range;
        Assert(radius <= 15, message: "Invalid Unfog Range", file: "AoWHSMap.PAS", line: 624);

        // { Original leaves Result undefined when a fog-only operation changes nothing. }
        if (!Status.Contains(HexSpriteMapStatuses.Editting))
        {
            if (PlayerIdExtensions.ToOriginal(player) >= 0)
            {
                result = MapContainer.GetMapLevel(level).UnFogExploreArea(X, Y, player, radius);
            }
            else
            {
                if (MapContainer.GetMapLevel(level).UnFogArea(X, Y, radius))
                {
                    result = FogExplorationChanges.Fog;
                }
            }
        }
        else
        {
            if (MapContainer.GetMapLevel(level).UnFogArea(X, Y, radius))
            {
                result = FogExplorationChanges.Fog;
            }
        }

        if (MapChangedLockCount == 0 && ((result.Contains(FogExplorationChanges.Fog) && FogEnabled) || (result.Contains(FogExplorationChanges.Exploration) && ExplorationEnabled && player == SeatedPlayer)))
        {
            MapChangedRadius(X, Y, L: level, radius);
        }

        return result;
    }

    // AoWHSMap.PAS:738
    public void ShowHexSelector()
    {
        if (!_hexSelectorVisible)
        {
            _hexSelectorVisible = true;
            _ = DynamicFixedVisibleHexSprite.AddChild(_backHexSelector);
            _ = DynamicFixedVisibleHexSprite.AddChild(_frontHexSelector);
            UpdateHexSelector();
        }
    }

    // AoWHSMap.PAS:748
    public void HideHexSelector()
    {
        if (_hexSelectorVisible)
        {
            _ = DynamicVisibleHexSprite.RemoveChild(_backHexSelector);
            _ = DynamicVisibleHexSprite.RemoveChild(_frontHexSelector);
            _ = DynamicFixedVisibleHexSprite.RemoveChild(_backHexSelector);
            _ = DynamicFixedVisibleHexSprite.RemoveChild(_frontHexSelector);
            _hexSelectorVisible = false;
        }
    }

    // AoWHSMap.PAS:867
    public void UpdateFPS(int fPS) => FPS = fPS;

    // AoWHSMap.PAS:892
    public void DrawSelectionRectangle(int pixelXSurface, int pixelYSurface, in Rect R, in LockedSurface lockedSurface)
    {
        if (R.Left > 0 && R.Top > 0 && pixelXSurface < R.Right && pixelYSurface < R.Bottom && R.Right < ViewWidth + pixelXSurface && R.Bottom < ViewHeight + pixelYSurface)
        {
            Color color = new(255, 143, 32);
            DrawLine(R.Left - pixelXSurface, R.Top - pixelYSurface, R.Right - pixelXSurface, R.Top - pixelYSurface, color, lockedSurface);
            DrawLine(R.Right - pixelXSurface, R.Top - pixelYSurface, R.Right - pixelXSurface, R.Bottom - pixelYSurface, color, lockedSurface);
            DrawLine(R.Right - pixelXSurface, R.Bottom - pixelYSurface, R.Left - pixelXSurface, R.Bottom - pixelYSurface, color, lockedSurface);
            DrawLine(R.Left - pixelXSurface, R.Bottom - pixelYSurface, R.Left - pixelXSurface, R.Top - pixelYSurface, color, lockedSurface);
        }
    }

    // AoWHSMap.PAS:666 advances a pointer one row. GetField retains that row order.
    public void DrawFog(in LockedSurface surface)
    {
        bool exploration = ExplorationEnabled || GetEngine().StrategicMap.SeatedPlayer is null;
        if (!FogEnabled && !exploration)
        {
            return;
        }

        MapLevel level = MapContainer.GetMapLevel(ViewMapLevel);
        for (int x = ViewHexX; x < ViewHexX + ViewWidthHex; x++)
        {
            HexGeometry.HexToPixel(x, ViewHexY, out int pixelX, out int pixelY);
            pixelX -= ViewPixelX + 8;
            pixelY -= ViewPixelY + 4;
            for (int y = ViewHexY; y < ViewHexY + ViewHeightHex; y++, pixelY += 32)
            {
                MapField field = level.GetField(x, y);
                bool unexplored = exploration && (SeatedPlayer is null || !field.GetExplored(SeatedPlayer));
                if (unexplored)
                {
                    ImageDraw.Required(GetEngine().GamePack.GeneralImages, index: 3).Show(pixelX, pixelY, lockedSurface: surface);
                }
                else if (FogEnabled && field.FogCount == 0)
                {
                    ImageDraw.Required(GetEngine().GamePack.GeneralImages, index: 1).Show(pixelX, pixelY, lockedSurface: surface);
                }
            }
        }
    }

    public void DrawGrid(in LockedSurface surface)
    {
        MapLevel level = MapContainer.GetMapLevel(ViewMapLevel);
        int maxX = ViewHexX + ViewWidthHex - 1, maxY = ViewHexY + ViewHeightHex - 1;
        for (int x = ViewHexX; x <= maxX; x++)
        {
            HexGeometry.HexToPixel(x, ViewHexY, out int pixelX, out int pixelY);
            pixelX = pixelX - ViewPixelX - 8;
            pixelY = pixelY - ViewPixelY - 4 + 4;
            for (int y = ViewHexY; y <= maxY; y++, pixelY += 32)
            {
                // AoWHSMap.PAS:659. The border test reads the stored terrain number, and -1 is not the border.
                if (level.GetField(x, y).TerrainNumber != TerrainType.Border.ToOriginal())
                {
                    ImageDraw.Required(GetEngine().GamePack.FlagControl.Flags, index: 7).Show(pixelX, pixelY, lockedSurface: surface);
                }
            }
        }
    }

    private static void DrawLine(int x1, int y1, int x2, int y2, Color color, in LockedSurface lockedSurface)
    {
        PixelFormat pixelFormatId = lockedSurface.PixelFormatId;
        if (pixelFormatId is PixelFormat.Rgb555 or PixelFormat.Argb1555 or PixelFormat.Rgb565)
        {
            int number2 = PixelFormats.Color2PixelInfo(color, lockedSurface.PixelFormatId, palette: null);
            DrawLine16(x1, y1, x2, y2, skip: 0, color: (ushort)number2, in lockedSurface);
        }
    }

    private static void DrawLine16(int x1, int y1, int x2, int y2, int skip, ushort color, in LockedSurface lockedSurface) => Blit.DrawLine16(x1, y1, x2, y2, skip, color, destination: lockedSurface.View());
}
