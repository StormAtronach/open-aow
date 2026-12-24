using System.Reflection;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Formats.Json;
using Aow.Formats.Tree;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Animations;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Game.UI.Grids;
using Aow.Game.UI.Windows;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Rtl.Localize;

namespace Aow.Game.Tests;

// Pins for the behavior the recovery corrected in issue 576. Each fact names the recovered unit.
// A fact that the current port still gets wrong fails until that port site is corrected.
[Collection("Engine")]
[EngineState]
public sealed class RecoveryReview576Tests
{
    private sealed class DialogRecorder : IDialogService
    {
        public DialogRequest? Request { get; private set; }

        public int Show(DialogRequest request)
        {
            Request = request;
            return 1;
        }
    }

    // A walking troop with one wound and no abilities. Army.Update and the shower read these members.
    private sealed class WoundedWalker(CustomNode? owner) : Troop(owner)
    {
        private int _hitPoints = 1;

        public override int Moves => 40;

        public override int GetMovePoints() => 40;

        public override int GetHitPoints() => _hitPoints;

        public override void SetHitPoints(sbyte value) => _hitPoints = value;

        public override int GetHits() => 10;

        public override int UnitGraphicsResourceIndex => 0;

        public override MoveTypes GetMoveTypes() => MoveTypes.Walking;

        public override bool GetAbilityEnabled(AbilityId abilityId) => false;

        public override int GetAbilityLevel(AbilityId abilityId) => 0;

        public override int GetUnitMoraleValue(PlayerId? player, int independentRelation) => 0;
    }

    // Army.PAS TWorldFXHS.NewFrame at 55796AC1. Spell Ward pushes -150, 10, 100, so a particle path
    // reaches about 100 on Z. The previous arguments were step 100 and height 10.
    [Fact]
    public void SpellWardArcReachesTheRecoveredHeight()
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        int seed = PresentationRandom.Seed;
        try
        {
            WorldEffectHexSprite sprite = new(null) { Holder = EngineFixture.Engine, EffectType = WorldEffectType.SpellWard, Frame = -1 };
            sprite.NewFrame(sender: null, e: EventArgs.Empty);
            int maximumHeight = 0;
            foreach (WorldEffectHexSprite effect in map.Effects)
            {
                if (effect.EffectType != WorldEffectType.SWParticle)
                {
                    continue;
                }

                for (int i = 0; i < effect.Path.Count; i++)
                {
                    Point3D? point = effect.Path[i];
                    if (point is not null)
                    {
                        maximumHeight = Math.Max(maximumHeight, Math.Abs(point.Z));
                    }
                }
            }

            Assert.InRange(maximumHeight, low: 90, high: 100);
        }
        finally
        {
            PresentationRandom.Seed = seed;
            map.Dispose();
        }
    }

    // Army.PAS TWorldFXHS.NewFrame handler at 55796AC1. The MessageBox text is "Error during NewFrame" and the caption
    // names the effect. The previous port passed those two strings the other way around (deviations.md section 130).
    [Fact]
    public void NewFrameReportsTheErrorTextBeforeTheCaption()
    {
        DialogRecorder recorder = new();
        IDialogService? previous = RtlHost.Dialogs;
        RtlHost.Dialogs = recorder;
        using IDisposable mapScope = EngineFixture.UseMap(null);
        try
        {
            WorldEffectHexSprite sprite = new(null) { Holder = EngineFixture.Engine, EffectType = WorldEffectType.SpellWard, Frame = -1 };
            sprite.NewFrame(sender: null, e: EventArgs.Empty);
            DialogRequest shown = Assert.NotNull(recorder.Request);
            Assert.Equal("Error during NewFrame", actual: shown.Text);
            Assert.StartsWith("Error - WorldfxHS", actualString: shown.Caption);
        }
        finally
        {
            RtlHost.Dialogs = previous;
        }
    }

    // GlobalTargetSpells.pas THealingShowersTE.Process. Under GateSwitches.EmulateOriginalBugs, a
    // healed army is animated even when the seated player cannot see it. Port mode gates the
    // animation on visibility so fogged hexes do not leak unit positions (docs/specs/deviations.md
    // section 82, pinned by PortReview578Tests.HealingShowersAnimatesOnlyVisibleHealedArmies).
    [Fact]
    public void HealingShowersAnimatesAHealedArmyThatIsNotVisible()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);
        using GamePack pack = GamePack.Create(null, holder: EngineFixture.Engine);
        using IDisposable packScope = EngineFixture.UsePack(pack);
        _ = new UnitGraphicsResource(pack.UnitGraphicsResources) { Holder = EngineFixture.Engine };
        HealingShowers spell = new(null, holder: EngineFixture.Engine);
        pack.SpellControl.RegisterSpell(spell);
        HealingAbility ability = new(null, holder: EngineFixture.Engine);
        pack.AbilityControl.RegisterAbility(ability);
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        try
        {
            MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = map };
            MapLevel level = new(container);
            level.CreateMapFieldList(7, height: 7);
            container.Width = 7;
            container.Height = 7;
            container.LevelCount = 1;
            map.MapContainer = container;
            IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);
            map.Status |= HexSpriteMapStatuses.Editting;
            map.SeatedPlayer = null;
            MapField field = container.GetField(1, 1, level: 0);
            field.SetTerrain(TerrainType.Grass);
            ArmyHexSprite sprite = new(null) { Holder = EngineFixture.Engine };
            sprite.Army.SetPlayer(null);
            WoundedWalker walker = new(null) { Holder = EngineFixture.Engine };
            Assert.True(sprite.Army.AddUnit(walker));
            Assert.True(map.PlaceHex(sprite, hexX: 1, hexY: 1, L: 0));
            HealingShowersTokenEvent tokenEvent = new(null) { Holder = EngineFixture.Engine };
            tokenEvent.Initialize(spellId: SpellId.HealingShowers, playerIndex: null, sourceId: 0, mana: 0);
            tokenEvent.SetLocation(x: 1, y: 1, layer: 0);
            int beforeCount = map.DynamicFixedVisibleHexSprite.Count;
            Assert.True(tokenEvent.Process(walker, executeCount: 50));
            Assert.Equal(6, actual: walker.GetHitPoints());
            int placedCount = 0;
            for (int i = 0; i < map.DynamicFixedVisibleHexSprite.Count; i++)
            {
                if (map.DynamicFixedVisibleHexSprite[i] is ImageSequenceAnimation)
                {
                    placedCount++;
                }
            }

            Assert.Equal(beforeCount + 1, actual: map.DynamicFixedVisibleHexSprite.Count);
            Assert.Equal(1, actual: placedCount);
        }
        finally
        {
            map.Dispose();
        }
    }

    // City.pas at 557AF2D0. TCivilStatusRStr ends with SlaveryRStr, whose text is Enslaved.
    [Fact]
    public void LastCivilStatusReadsEnslaved() => Assert.Equal("Enslaved", actual: CityScreen.CivilStatusTexts[6]);

    // AoWTitleScene.pas TitleButtons. The first button is ScenarioRStr, whose text is Scenario. Filled at 0041B130.
    [Fact]
    public void FirstTitleButtonReadsScenario() => Assert.Equal("Scenario", actual: TitleCaptions.TitleButtons[0]);

    // PageTurnCtrl.pas BltColumn at 5580ACC8. An unsigned height of 0 still copies one pixel. No caller passes 0.
    [Fact]
    public void BltColumnCopiesOnePixelWhenHeightIsZero()
    {
        byte[] source = new byte[8];
        byte[] destination = new byte[8];
        source[0] = 0xAB;
        source[1] = 0xCD;
        PageTurnControl.BlitColumn(source, source: 0, sourcePitch: 4, destinationMemory: destination, destination: 0, destinationPitch: 4, height: 0);
        Assert.Equal((byte)0xAB, actual: destination[0]);
        Assert.Equal((byte)0xCD, actual: destination[1]);
        Assert.Equal((byte)0, actual: destination[2]);
    }

    // PageTurnCtrl.pas BltColumn at 5580ACC8. Height 2 copies one pair and height 3 copies that pair plus one pixel.
    [Fact]
    public void BltColumnCopiesHeightPixelsWhenHeightIsPositive()
    {
        byte[] source = [1, 2, 3, 4, 5, 6, 7, 8];
        byte[] twoPixelDestination = new byte[8];
        PageTurnControl.BlitColumn(source, source: 0, sourcePitch: 2, destinationMemory: twoPixelDestination, destination: 0, destinationPitch: 2, height: 2);
        Assert.Equal(new byte[] { 1, 2, 3, 4, 0, 0, 0, 0 }, actual: twoPixelDestination);
        byte[] threePixelDestination = new byte[8];
        PageTurnControl.BlitColumn(source, source: 0, sourcePitch: 2, destinationMemory: threePixelDestination, destination: 0, destinationPitch: 2, height: 3);
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6, 0, 0 }, actual: threePixelDestination);
    }

    // AoWTBWindow.pas TCUpdatePlayerIndicator at 00457584. The width counts every combat-map player.
    // Turn order is a subset, so two players and an empty turn order size the frame to 14.
    [Fact]
    public void CombatIndicatorCountsEveryCombatPlayer()
    {
        using IDisposable combatScope = EngineFixture.UseCombatMap(EngineFixture.Engine.CombatMap);
        Component owner = new();
        UIContext ui = new(EngineFixture.Engine);
        CombatMap? combatMap = null;
        TacticalBattle? battle = null;
        try
        {
            combatMap = new CombatMap(null, holder: EngineFixture.Engine);
            battle = new TacticalBattle(null) { Holder = EngineFixture.Engine };
            _ = new TacticalBattlePlayer(battle.CombatData.Players);
            _ = new TacticalBattlePlayer(battle.CombatData.Players);
            combatMap.SetCombat(battle);
            Assert.Equal(2, actual: combatMap.Players.GetCount());
            Assert.Empty(battle.CombatData.TurnOrder);
            TaskBar taskBar = ui.Add(new TaskBar(ui));
            SetMember(taskBar, name: nameof(TaskBar.CombatPlayerIndicatorFrame), value: new Frame(owner));
            SetMember(taskBar, name: nameof(TaskBar.CombatMessageEdit), value: new Edit(owner));
            taskBar.UpdateCombatPlayerIndicator();
            Assert.Equal(14, actual: taskBar.CombatPlayerIndicatorFrame.WinWidth);
            Assert.Equal(292, actual: taskBar.CombatMessageEdit.Alignment.RightOffset);
            Assert.False(taskBar.CombatPlayerIndicatorFrame.Aligned);
            Assert.False(taskBar.CombatMessageEdit.Aligned);
        }
        finally
        {
            combatMap?.Dispose();
            battle?.Dispose();
            ui.Dispose();
        }
    }

    // intf_P1_14.inc msAll is [msCosmos..msSecret]. The export at 558E8048 is the bytes FF 00.
    // WizardsTower.pas:163 GenerateSettings passes the tower's sphere set, which starts as that value.
    // A level-2 Secret spell is inside the set. A level-2 None spell is ordinal 8 and sits on the next bit.
    [Fact]
    public void TowerSpellDrawReadsEverySphereExceptNone()
    {
        Action<string> previousMessage = LegacyApplication.MessageHandler;
        LegacyApplication.MessageHandler = _ => { };
        using GamePack pack = GamePack.Create(null, holder: EngineFixture.Engine);
        using IDisposable packScope = EngineFixture.UsePack(pack);
        pack.SpellControl.RegisterSpell(new SphereSpell(SpellId.FromInt32(2), sphere: MagicSphere.Secret, level: 2));
        pack.SpellControl.RegisterSpell(new SphereSpell(SpellId.FromInt32(4), sphere: MagicSphere.None, level: 2));
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        WizardsTower tower = new(null) { Holder = EngineFixture.Engine };
        WizardsTower? noneTower = null;
        try
        {
            tower.GenerateSettings();
            Assert.Equal(SpellId.FromInt32(2), actual: tower.SpellId);

            using GamePack nonePack = GamePack.Create(null, holder: EngineFixture.Engine);
            using IDisposable nonePackScope = EngineFixture.UsePack(nonePack);
            nonePack.SpellControl.RegisterSpell(new SphereSpell(SpellId.FromInt32(4), sphere: MagicSphere.None, level: 2));
            noneTower = new(null) { Holder = EngineFixture.Engine };
            noneTower.GenerateSettings();
            Assert.Null(noneTower.SpellId);
        }
        finally
        {
            noneTower?.Dispose();
            tower.Dispose();
            map.Dispose();
            LegacyApplication.MessageHandler = previousMessage;
        }
    }

    // The shipped progress title is LoadingRStr, a colon, a space and the file name. The recovered source used a space and no colon.
    // Line 527 sends a demo map that does not show every player to ReturnToTitle at line 503.
    [Fact]
    public void TutorialLoadShowsTheRecoveredTitleAndReturnsADemoMapToTheTitle()
    {
        StrategicMap? previousCurrent = StrategicMap.Current;
        SongPlayer? previousPlayer = AudioHost.SongPlayer;
        SoundSystem? previousSound = AudioHost.SoundSystem;
        string previousDirectory = RtlHost.Files.CurrentDirectory;
        DemoLoadEngine engine = new();
        Component owner = new();
        UIContext? ui = null;
        string? tutorial = null;
        try
        {
            AudioHost.SoundSystem = null;
            AudioHost.SongPlayer = new SongPlayer();
            engine.StartupDirectory = EngineFixture.Root;
            SetDemo(engine, enabled: true);
            ui = BuildLoadSurface(engine, owner);
            ui.General.WindowsHidden = false;
            ui.General.RealmVisible = true;
            // HideWindows copies the control window. The base copy copies the realm window, which stays visible.
            ui.ControlWindow.MainWindow.Visible = false;
            HoldVisible(ui.RealmWindow.Window);
            tutorial = Path.Combine(RtlHost.Files.CurrentDirectory, "TUTORIAL.HSM");
            File.WriteAllBytes(tutorial, bytes: GameFiles.Write(TutorialMap()));
            try
            {
                _ = General.LoadGame(ui.General, name: "TUTORIAL.HSM");
            }
            catch (NullReferenceException error) when (error.TargetSite is { } site && site.DeclaringType == typeof(TitleScene) && site.Name == nameof(TitleScene.ShowScene))
            {
                // ShowScene stops at TitleScene.Startup.cs:21 because BuildLoadSurface does not load the layout,
                // leaving TitleSceneImages null.
                Assert.Null(ui.TitleScene.TitleSceneImages);
            }

            Assert.Equal("Loading: TUTORIAL.HSM...", actual: ui.ProgressDialog.TitleLabel.Text);
            Assert.True(ui.General.WindowsHidden);
            Assert.False(ui.General.RealmVisible);
        }
        finally
        {
            if (tutorial is not null && File.Exists(tutorial))
            {
                File.Delete(tutorial);
            }

            ui?.Dispose();
            owner.Dispose();
            engine.Dispose();
            AudioHost.SongPlayer = previousPlayer;
            AudioHost.SoundSystem = previousSound;
            _ = RtlHost.Files.SetCurrentDirectory(previousDirectory);
            StrategicMap.Current = previousCurrent;
        }
    }

    // A level-2 spell whose sphere and level the tower draw can see. The pack list is otherwise empty.
    private sealed class SphereSpell : Spell
    {
        public SphereSpell(SpellId spellId, MagicSphere sphere, int level) : base(null, holder: EngineFixture.Engine, spellId: spellId)
        {
            MagicSphere = sphere;
            SpellLevel = level;
        }
    }

    // A bare engine. ReadGameBeside returns a map and does not read a file. The borrowed registry is the fixture's.
    private sealed class DemoLoadEngine : GameEngine
    {
        public DemoLoadEngine() : base(null)
        {
            Registry = EngineFixture.Engine.Registry;
            // Language stays 0, so a resource string comes back unchanged.
            Dictionary = new IvBinaryDictionary();
        }

        public override void Dispose()
        {
            Dictionary.Dispose();
            base.Dispose();
        }

        public override GameMap ReadGameBeside(string fileName, ProgressEvent? progress, GameProfile profile, ICollection<DroppedObject>? dropped = null, bool edit = false)
            => new StrategicMap(null, holder: this);
    }

    // LoadGame reads the file before it changes the screen. This engine installs a map and does not read these bytes.
    private static JsonObject TutorialMap()
    {
        JsonObject level = new JsonObject()
            .Add("$class", new JsonString("MapLevel"))
            .Add("$slot", new JsonInteger(0))
            .Add("Width", new JsonInteger(1))
            .Add("Height", new JsonInteger(1))
            .Add("Fields", new JsonArray().Add(new JsonArray().Add(new JsonObject().Add("HexSpriteList", new JsonArray()))));
        JsonObject container = new JsonObject()
            .Add("$class", new JsonString("MapContainer"))
            .Add("$slot", new JsonInteger(6))
            .Add("Width", new JsonInteger(48))
            .Add("Height", new JsonInteger(1))
            .Add("LevelCount", new JsonInteger(1))
            .Add("Children", new JsonArray().Add(level));
        JsonObject players = new JsonObject().Add("Children", new JsonArray()
            .Add(new JsonObject().Add("$class", new JsonString("Player")).Add("$slot", new JsonInteger(0)).Add("PlayerIndex", new JsonInteger(0)))
            .Add(new JsonObject().Add("$class", new JsonString("Player")).Add("$slot", new JsonInteger(1)).Add("PlayerIndex", new JsonInteger(1))));
        JsonObject root = new JsonObject()
            .Add("$class", new JsonString("StrategicMap"))
            .Add("Day", new JsonInteger(4))
            .Add("Players", players)
            .Add("StructureControl", new JsonObject().Add("CityCount", new JsonInteger(2)))
            .Add("Children", new JsonArray().Add(container));
        return new JsonObject()
            .Add("$format", new JsonString(OwnFormat.FormatName))
            .Add("$version", new JsonInteger(OwnFormat.CurrentVersion))
            .Add("$kind", new JsonString("save"))
            .Add("$container", new JsonObject().Add("profile", new JsonString("world-hsm")).Add("compression", new JsonString("cfs")).Add("level", new JsonInteger(2)))
            .Add("root", root);
    }

    private static void SetDemo(GameEngine engine, bool enabled)
    {
        PropertyInfo property = typeof(GameEngine).GetProperty(nameof(GameEngine.Demo), bindingAttr: BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(nameof(GameEngine.Demo));
        MethodInfo setter = property.GetSetMethod(nonPublic: true)
            ?? throw new InvalidOperationException(nameof(GameEngine.Demo));
        _ = setter.Invoke(obj: engine, parameters: [enabled]);
    }

    private static void HoldVisible(UIComponent component)
    {
        FieldInfo field = typeof(UIComponent).GetField(name: "_visible", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The window visibility field is missing.");
        field.SetValue(obj: component, value: true);
    }

    // The windows LoadGame, HideWindows and ReturnToTitle read. ShowScene stops at TitleScene.Startup.cs:21
    // because the layout is not loaded and TitleSceneImages is null.
    private static UIContext BuildLoadSurface(GameEngine engine, Component owner)
    {
        UIContext ui = new(engine);
        General general = ui.Add(new General(ui));
        general.Manager = new WindowManager(owner);
        ProgressDialog progress = ui.Add(new ProgressDialog(ui));
        SetMember(progress, name: nameof(ProgressDialog.TitleLabel), value: new Label(owner));
        SetMember(progress, name: nameof(ProgressDialog.StatusLabel), value: new Label(owner));
        SetMember(progress, name: nameof(ProgressDialog.Window), value: new Window(owner));
        SetMember(progress, name: nameof(ProgressDialog.ProgressBar), value: new Gauge(owner));
        TitleScene titleScene = ui.Add(new TitleScene(ui));
        SetMember(titleScene, name: nameof(TitleScene.Window), value: new UserWindow(owner));
        TitleWindow titleWindow = ui.Add(new TitleWindow(ui));
        SetMember(titleWindow, name: nameof(TitleWindow.MainWindow), value: new Window(owner));
        TaskBar taskBar = ui.Add(new TaskBar(ui));
        SetMember(taskBar, name: nameof(TaskBar.TaskWindow), value: new Window(owner));
        PlayerInfoWindow playerInfo = ui.Add(new PlayerInfoWindow(ui));
        SetMember(playerInfo, name: nameof(PlayerInfoWindow.MainWindow), value: new Window(owner));
        ControlWindow controlWindow = ui.Add(new ControlWindow(ui));
        SetMember(controlWindow, name: nameof(ControlWindow.MainWindow), value: new Window(owner));
        UnitWindow unitWindow = ui.Add(new UnitWindow(ui));
        SetMember(unitWindow, name: nameof(UnitWindow.MainWindow), value: new Window(owner));
        RealmWindow realmWindow = ui.Add(new RealmWindow(ui));
        SetMember(realmWindow, name: nameof(RealmWindow.Window), value: new Window(owner));
        MagicWindow magicWindow = ui.Add(new MagicWindow(ui));
        SetMember(magicWindow, name: nameof(MagicWindow.Window), value: new Window(owner));
        ScannerWindow scannerWindow = ui.Add(new ScannerWindow(ui));
        SetMember(scannerWindow, name: nameof(ScannerWindow.MainWindow), value: new Window(owner));
        SetMember(scannerWindow, name: nameof(ScannerWindow.Scanner), value: new Scanner(owner));
        InfoWindow infoWindow = ui.Add(new InfoWindow(ui));
        SetMember(infoWindow, name: nameof(InfoWindow.MainWindow), value: new Window(owner));
        ChatWindow chatWindow = ui.Add(new ChatWindow(ui));
        SetMember(chatWindow, name: nameof(ChatWindow.MainWindow), value: new Window(owner));
        MapWindow mapWindow = ui.Add(new MapWindow(ui));
        mapWindow.MainWindow = new Window(owner);
        CombatScanner combatScanner = ui.Add(new CombatScanner(ui));
        SetMember(combatScanner, name: nameof(CombatScanner.Scanner), value: new Scanner(owner));
        return ui;
    }

    private static void SetMember(object target, string name, object value)
    {
        PropertyInfo property = target.GetType().GetProperty(name, bindingAttr: BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(name);
        property.SetValue(obj: target, value: value);
    }
}
