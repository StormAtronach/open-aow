using System.Reflection;
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Events;
using Aow.Game.Layout;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Game.UI.Windows;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using UnitAlignment = Aow.Game.Units.Alignment;

namespace Aow.Game.Tests;

/// <summary>
/// Headless pins for clear defects of the original dialogs. These use plain controls where the
/// behavior does not depend on the layout, and the engine fixture's null audio and display hosts.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class OriginalDialogBugTests
{
    [Fact]
    public void HeroScrollMovesTheThreeHeroColumnsAndLeavesThePlaceColumn()
    {
        using UnitMapScope scope = new();
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        using RealmWindow dialog = ui.Add(new RealmWindow(ui));
        List<ArmyHexSprite> sprites = [];
        try
        {
            scope.Map.SeatedPlayer = PlayerId.Player1;
            DialogControls.Fill(dialog, owner);
            for (int i = 0; i < 6; i++)
            {
                ArmyHexSprite sprite = new(null) { Holder = EngineFixture.Engine };
                sprites.Add(sprite);
                Army army = sprite.Army ?? throw new InvalidOperationException("The army is missing.");
                army.SetPlayer(PlayerId.Player1);
                Hero hero = new(null)
                {
                    Holder = EngineFixture.Engine,
                    Player = PlayerId.Player1,
                    HeroName = $"hero{i}",
                    HeroResource = new HeroResource(null) { Holder = EngineFixture.Engine },
                };
                Assert.True(army.AddUnit(hero));
                _ = scope.Map.Players.GetPlayers(PlayerId.Player1).Armies.AddChild(army);
            }

            dialog.UpdateHeroes();
            Assert.Equal(6, dialog.HeroNameList.Items.Count);
            dialog.HeroScrollBar.SetPositionUnclamped(1);
            dialog.HeroScrollBarChange();

            Assert.Equal(1, dialog.HeroNameList.ListOffset);
            Assert.Equal(1, dialog.HeroHealthList.ListOffset);
            Assert.Equal(1, dialog.HeroLevelList.ListOffset);
            Assert.Equal(0, dialog.PlaceNameList.ListOffset);
        }
        finally
        {
            foreach (ArmyHexSprite sprite in sprites)
            {
                sprite.Dispose();
            }
        }
    }

    [Fact]
    public void GlobalEnchantmentOwnerAndUpkeepButtonsSortTheirOwnColumns()
    {
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        using General general = ui.Add(new General(ui));
        using MagicWindow dialog = ui.Add(new MagicWindow(ui));
        using GlobalEnchantment first = new(null) { Holder = EngineFixture.Engine };
        using GlobalEnchantment second = new(null) { Holder = EngineFixture.Engine };
        using GlobalEnchantment third = new(null) { Holder = EngineFixture.Engine };
        DialogControls.Fill(dialog, owner);
        Add(dialog, name: "Beta", owner: "Zed", upkeep: "20", enchantment: first);
        Add(dialog, name: "Gamma", owner: "Amy", upkeep: "5", enchantment: second);
        Add(dialog, name: "Alpha", owner: "Mia", upkeep: "10", enchantment: third);

        dialog.GlobalNameSortBtnClick();

        Assert.Equal(["Gamma", "Alpha", "Beta"], Names(dialog.GlobalEnchantmentList));
        Assert.Equal(["Amy", "Mia", "Zed"], Names(dialog.GlobalNameList));
        Assert.Equal(["5", "10", "20"], Names(dialog.GlobalUpkeepList));

        dialog.GlobalNameSortBtnClick();

        Assert.Equal(["Beta", "Alpha", "Gamma"], Names(dialog.GlobalEnchantmentList));
        Assert.Equal(["Zed", "Mia", "Amy"], Names(dialog.GlobalNameList));

        dialog.GlobalUpkeepSortBtnClick();

        Assert.Equal(["Gamma", "Alpha", "Beta"], Names(dialog.GlobalEnchantmentList));
        Assert.Equal(["Amy", "Mia", "Zed"], Names(dialog.GlobalNameList));
        Assert.Equal(["5", "10", "20"], Names(dialog.GlobalUpkeepList));

        dialog.GlobalUpkeepSortBtnClick();

        Assert.Equal(["Beta", "Alpha", "Gamma"], Names(dialog.GlobalEnchantmentList));
        Assert.Equal(["20", "10", "5"], Names(dialog.GlobalUpkeepList));
        return;

        static void Add(MagicWindow dialog, string name, string owner, string upkeep, GlobalEnchantment enchantment)
        {
            _ = dialog.GlobalEnchantmentList.Items.AddObject(name, item: enchantment);
            _ = dialog.GlobalNameList.Items.Add(owner);
            _ = dialog.GlobalUpkeepList.Items.Add(upkeep);
        }
    }

    [Fact]
    public void StrengthGraphLabelsTheStrengthMaximum()
    {
        using UnitMapScope scope = new();
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        using UIGraphics graphics = ui.Add(new UIGraphics());
        using ResultsWindow dialog = ui.Add(new ResultsWindow(ui));
        DialogControls.Fill(dialog, owner);
        InterfaceImageLibrary endScene = new(owner);
        endScene.SetImageReference(13, reference: -1);
        SetProperty(graphics, nameof(UIGraphics.EndScene), endScene);
        Player player = scope.Map.Players.GetPlayers(PlayerId.Player1);
        player.PlayerRace = 0;
        SetProperty(dialog, nameof(ResultsWindow.Players), new List<byte> { (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player1) });
        dialog.StrengthCheckBox.Checked = true;
        SetField(dialog, "_maxStrength", 17);
        SetField(dialog, "_maxStructures", 99);
        LockedSurface surface = default;

        dialog.DrawGraphs(surface);

        Assert.Equal("17", dialog.KeyMaximumLabel.Text);
    }

    [Theory]
    [InlineData(42, false)]
    [InlineData(42, true)]
    [InlineData(99, false)]
    [InlineData(99, true)]
    public void UnitSpellDialogClosesWithoutACasterWhenTheHeroLookupFails(int casterSourceId, bool visible)
    {
        using UnitMapScope scope = new();
        Troop nonHero = new(null) { Holder = EngineFixture.Engine, UnitId = 42 };
        _ = scope.Register(nonHero);
        string previousImagePath = ImageLibraries.BaseImageLibraryPath;
        Action<string> previousMessage = LegacyApplication.MessageHandler;
        try
        {
            LegacyApplication.MessageHandler = static _ => { };
            ImageLibraries.BaseImageLibraryPath = EngineFixture.Root + Path.DirectorySeparatorChar;
            using UIContext ui = new(EngineFixture.Engine);
            LayoutSession session = new();
            _ = ui.Load(session, module: new UIGraphics());
            _ = ui.Load(session, module: new UIFonts());
            _ = ui.Load(session, module: new General(ui));
            _ = ui.Add(new MapEvents(ui));
            CastUnitSpellDialog dialog = ui.Load(session, module: new CastUnitSpellDialog(ui));
            dialog.Window.Visible = visible;
            CountingUnitSpellCaster caster = new(null)
            {
                Holder = EngineFixture.Engine,
                CasterSpellId = SpellId.ConcealArea,
                CasterSourceId = casterSourceId,
            };

            MapEvents.ShowUnitSpellCaster(dialog, caster);

            Assert.False(dialog.Window.Visible);
            Assert.Null(dialog.CasterOrNull);
            Assert.Equal(1, caster.ReleaseCount);
            Assert.Equal(0, caster.Release());
        }
        finally
        {
            ImageLibraries.BaseImageLibraryPath = previousImagePath;
            LegacyApplication.MessageHandler = previousMessage;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HeroUpgradeCompletesAndReleasesWhenTheHeroIsGone(bool visible)
    {
        using UnitMapScope scope = new();
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        using HeroUpgradeDialog dialog = ui.Add(new HeroUpgradeDialog(ui));
        DialogControls.Fill(dialog, owner);
        dialog.Window.Hidden += (_, _) => dialog.DlgHide();
        dialog.Window.Visible = visible;
        CountingHeroUpgradeEventLog eventValue = new(null!) { UnitId = 99 };
        int completions = 0;

        HeroUpgradeDialog.ShowHeroUpgrade(dialog, eventValue: eventValue, completed: _ => completions++);

        Assert.False(dialog.Window.Visible);
        Assert.Equal(1, completions);
        Assert.Equal(1, eventValue.ReleaseCount);
        Assert.Equal(0, eventValue.Release());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CityNegotiationCompletesAndReleasesWhenTheCityIsGone(bool visible)
    {
        using UnitMapScope scope = new();
        using MapContainer container = AttachContainer(scope.Map);
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        using CityJoinDialog dialog = ui.Add(new CityJoinDialog(ui));
        DialogControls.Fill(dialog, owner);
        dialog.Window.Hidden += (_, _) => dialog.DlgHide();
        dialog.Window.Visible = visible;
        CountingNegotiateRequestEventLog eventValue = new(null) { Hex = new MapCoordinate(0, 0, 0) };
        int completions = 0;

        CityJoinDialog.ShowCityNegotiation(dialog, eventValue: eventValue, done: _ => completions++);

        Assert.False(dialog.Window.Visible);
        Assert.Equal(1, completions);
        Assert.Equal(1, eventValue.ReleaseCount);
        Assert.Equal(0, eventValue.Release());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CosmagicSurgeryReleasesEachCasterOnceAcrossReplacementAndHide(bool visible)
    {
        using UnitMapScope scope = new();
        using Troop troop = new(null) { Holder = EngineFixture.Engine, UnitId = 42 };
        _ = scope.Register(troop);
        string previousImagePath = ImageLibraries.BaseImageLibraryPath;
        Action<string> previousMessage = LegacyApplication.MessageHandler;
        try
        {
            LegacyApplication.MessageHandler = static _ => { };
            ImageLibraries.BaseImageLibraryPath = EngineFixture.Root + Path.DirectorySeparatorChar;
            using UIContext ui = new(EngineFixture.Engine);
            LayoutSession session = new();
            _ = ui.Load(session, module: new UIGraphics());
            _ = ui.Load(session, module: new UIFonts());
            _ = ui.Load(session, module: new General(ui));
            CosmagicSurgeryDialog dialog = ui.Load(session, module: new CosmagicSurgeryDialog(ui));
            Frame faceFrame = dialog.Window.Children.OfType<Frame>().Single(frame => frame.Name == "FaceFrame");
            Button castButton = dialog.Window.Children.OfType<Button>().Single(button => button.Name == "CastBtn");
            CountingCosmagicSurgerySpellCaster first = new(null)
            {
                Holder = EngineFixture.Engine,
                TargetUnitId = troop.UnitId,
            };
            CountingCosmagicSurgerySpellCaster second = new(null)
            {
                Holder = EngineFixture.Engine,
                TargetUnitId = 99,
            };
            dialog.Execute(first);
            dialog.Window.Visible = visible;

            dialog.Execute(second);
            Exception? drawError = Record.Exception(() =>
            {
                if (dialog.Window.Visible)
                {
                    dialog.DrawFace(faceFrame, lockedSurface: default, offset: 0);
                }
            });
            Exception? castError = Record.Exception(() =>
            {
                int x = dialog.Window.WinLeft + castButton.WinLeft + 1;
                int y = dialog.Window.WinTop + castButton.WinTop + 1;
                dialog.Window.CheckMouseDown(MouseButton.Left, shift: ShiftStates.None, x, y);
                dialog.Window.CheckMouseUp(MouseButton.Left, shift: ShiftStates.None, x, y);
            });
            dialog.CancelBtnClick();

            Assert.Null(drawError);
            Assert.Null(castError);
            Assert.False(dialog.Window.Visible);
            Assert.Equal(1, first.ReleaseCount);
            Assert.Equal(1, second.ReleaseCount);
            Assert.Equal(0, first.Release());
            Assert.Equal(0, second.Release());
        }
        finally
        {
            ImageLibraries.BaseImageLibraryPath = previousImagePath;
            LegacyApplication.MessageHandler = previousMessage;
        }
    }

    // Issue 680, deviations.md section 168: the first event is also completed, except under emulation.
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public void WizardsTowerReleasesTheReplacedEvent(bool emulate, int replacedCompletions)
    {
        using EmulatedOriginalBugs emulation = new(emulate);
        using UnitMapScope scope = new();
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        using WizardsTowerDialog dialog = ui.Add(new WizardsTowerDialog(ui));
        using WizardsTower firstTower = new(null) { Holder = EngineFixture.Engine };
        using WizardsTower secondTower = new(null) { Holder = EngineFixture.Engine };
        DialogControls.Fill(dialog, owner);
        dialog.Window.Hidden += (_, _) => dialog.DlgHide();
        CountingEnterWizardsTowerEventLog first = new(null) { Tower = firstTower };
        CountingEnterWizardsTowerEventLog second = new(null) { Tower = secondTower };
        int firstCompletions = 0;
        int secondCompletions = 0;
        WizardsTowerDialog.ShowTower(dialog, eventValue: first, done: _ => firstCompletions++);

        WizardsTowerDialog.ShowTower(dialog, eventValue: second, done: _ => secondCompletions++);

        Assert.Equal(1, first.ReleaseCount);
        Assert.Equal(0, second.ReleaseCount);
        Assert.Equal(replacedCompletions, firstCompletions);
        Assert.Equal(0, secondCompletions);
        Assert.True(dialog.Window.Visible);
        dialog.Window.Visible = false;
        Assert.Equal(1, second.ReleaseCount);
        Assert.Equal(replacedCompletions, firstCompletions);
        Assert.Equal(1, secondCompletions);
        Assert.Equal(0, first.Release());
        Assert.Equal(0, second.Release());
    }

    // Issue 661, deviations.md section 156: the window of the tower shows the doubled price too.
    [Theory]
    [InlineData(false, ".", 2)]
    [InlineData(true, ",", 1)]
    public void WizardTowerPricesFollowTheOriginalOnlyUnderEmulation(bool emulate, string mark, int manaFactor)
    {
        using EmulatedOriginalBugs emulation = new(emulate);
        using UnitMapScope scope = new();
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        using WizardsTowerDialog dialog = ui.Add(new WizardsTowerDialog(ui));
        using WizardsTower tower = new(null!) { Holder = EngineFixture.Engine };
        DialogControls.Fill(dialog, owner);
        dialog.Window.Hidden += (_, _) => dialog.DlgHide();
        SpellControl spellControl = EngineFixture.Engine.GamePack.SpellControl;
        SpellId spellId = SpellId.Bless;
        Bless? added = null;
        if (spellControl[spellId] is null)
        {
            added = new Bless(null!, holder: EngineFixture.Engine);
            spellControl.RegisterSpell(added);
        }

        try
        {
            MemberNames.Field(typeof(WizardsTower), name: "SpellId")!.SetValue(tower, value: spellId);
            CountingEnterWizardsTowerEventLog visit = new(null) { Tower = tower };
            Spell spell = spellControl[spellId]!;
            EngineFixture.Engine.StrategicMap.GlobalMagicControl.IncrementDoubleSphereManaCount(spell.MagicSphere);

            WizardsTowerDialog.ShowTower(dialog, eventValue: visit, done: static _ => { });

            Assert.Contains($": {manaFactor * spell.BaseManaCost} ", actualString: dialog.SpellCostLabel.Text, comparisonType: StringComparison.Ordinal);
            Assert.EndsWith("gold" + mark, actualString: dialog.PriceLabel.Text, comparisonType: StringComparison.Ordinal);
            Assert.StartsWith("For ", actualString: dialog.PriceLabel.Text, comparisonType: StringComparison.Ordinal);
            dialog.Window.Visible = false;
            Assert.Equal(0, visit.Release());
        }
        finally
        {
            if (added is not null && ReferenceEquals(spellControl[spellId], added))
            {
                spellControl.UnregisterSpell(added);
            }
        }
    }

    [Fact]
    public void HeroJoinDoesNotShowAClearedEventAfterAFailedReplacementLookup()
    {
        using UnitMapScope scope = new();
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        using HeroJoinDialog dialog = ui.Add(new HeroJoinDialog(ui));
        DialogControls.Fill(dialog, owner);
        dialog.HeroJoinDialogCreate();
        dialog.Window.Hidden += (_, _) => dialog.DlgHide();
        dialog.Window.Visible = true;
        HeroJoinEventLog eventValue = new(null, holder: EngineFixture.Engine) { FirstUnitId = 99 };

        HeroJoinDialog.ShowHeroJoin(dialog, eventValue, done: static _ => { });

        Assert.False(dialog.Window.Visible);
        Assert.Equal(0, eventValue.Release());
        dialog.HeroJoinDialogDestroy();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void SpellBookClosesWhenTheCastingHeroIsGone(bool combat, bool visible)
    {
        using UnitMapScope scope = new();
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        using SpellBook dialog = ui.Add(new SpellBook(ui));
        DialogControls.Fill(dialog, owner);
        dialog.SpellBookCreate();
        dialog.Book.Visible = visible;
        AbilityActivation activation = new(null)
        {
            Holder = EngineFixture.Engine,
            UnitId = 99,
            AbilityId = AbilityId.SpellCasting,
        };

        if (combat)
        {
            dialog.ShowCombatCasting(activation);
        }
        else
        {
            dialog.ShowCasting(activation);
        }

        Assert.False(dialog.Book.Visible);
        Assert.Equal(0, activation.Release());
        dialog.SpellBookDestroy();
    }

    [Theory]
    [InlineData(1, 0, 1)]
    [InlineData(0, 1, 0)]
    public void SelectedUnitBackgroundGuardReadsTheSortedUnit(int unsortedAlignment, int sortedAlignment, int expectedBackgroundDraws)
    {
        using UnitMapScope scope = new();
        using UIContext ui = new(EngineFixture.Engine);
        using General general = ui.Add(new General(ui));
        using UIGraphics graphics = ui.Add(new UIGraphics());
        using ControlWindow dialog = ui.Add(new ControlWindow(ui));
        RecordingImage background = new() { Width = 1, Height = 1 };
        InterfaceImageLibrary backgrounds = new(graphics);
        backgrounds.SetImage(0, image: background);
        SetProperty(graphics, nameof(UIGraphics.UnitBackgrounds), backgrounds);
        RecordingImage preview = new() { Width = 1, Height = 1 };
        using Army army = new(null) { Holder = EngineFixture.Engine };
        PreviewTroop unsorted = new((UnitAlignment)unsortedAlignment, preview);
        PreviewTroop sorted = new((UnitAlignment)sortedAlignment, preview);
        Assert.True(army.AddUnit(unsorted));
        Assert.True(army.AddUnit(sorted));
        general.UnitList = army;
        general.SelectedUnits[0] = 1;
        Rect rectangle = new(0, 0, 10, 10);
        LockedSurface surface = new() { Width = 10, Height = 10, ClipRectangle = rectangle };

        dialog.DrawUnit(0, R: rectangle, lockedSurface: ref surface);

        Assert.Equal(1, sorted.Shows);
        Assert.Equal(0, unsorted.Shows);
        Assert.Equal(expectedBackgroundDraws, background.Draws);
    }

    [Fact]
    public void CombatExplorationDebugTextNamesTheDisabledState()
    {
        using UnitMapScope scope = new();
        using IDisposable previousCombat = EngineFixture.UseCombatMap(EngineFixture.Engine.CombatMapOrNull);
        using CombatMap combat = new(null, holder: EngineFixture.Engine);
        using MapContainer container = AttachContainer(combat);
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        using MapWindow dialog = ui.Add(new MapWindow(ui));
        dialog.MainWindow = new Window(owner);
        dialog.MapViewer = new HexSpriteMapViewer(owner);
        bool previousDebug = EngineFixture.Engine.Debug;
        EngineFixture.Engine.Debug = true;
        string? message = null;
        combat.ShowingMessage += (_, args) => message = args.Info.Text;
        ushort key = 118;
        try
        {
            dialog.MapWindowKeyDown(dialog.MainWindow, ref key, shift: ShiftStates.None);

            Assert.False(combat.ExplorationEnabled);
            Assert.Equal("Exploration Disabled", message);
        }
        finally
        {
            EngineFixture.Engine.Debug = previousDebug;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConstructDialogExecuteClosesWhenTheConstructingUnitIsGone(bool visible)
    {
        using UnitMapScope scope = new();
        using MapContainer container = AttachContainer(scope.Map);
        using LocatedUnitList location = new(new MapCoordinate(0, 0, 0)) { Holder = EngineFixture.Engine };
        using Troop troop = new(location) { Holder = EngineFixture.Engine, UnitId = 42 };
        _ = scope.Register(troop);
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        using General general = ui.Add(new General(ui));
        using ConstructDialog dialog = ui.Add(new ConstructDialog(ui));
        DialogControls.Fill(dialog, owner);
        dialog.Window.Hidden += (_, _) => dialog.DlgHide();
        AbilityActivation first = new(null)
        {
            Holder = EngineFixture.Engine,
            UnitId = troop.UnitId,
            AbilityId = AbilityId.Construct,
        };
        dialog.Execute(first);
        dialog.Window.Visible = visible;
        scope.Map.UnitControl.UnregisterUnit(troop);
        AbilityActivation second = new(null)
        {
            Holder = EngineFixture.Engine,
            UnitId = troop.UnitId,
            AbilityId = AbilityId.Construct,
        };

        dialog.Execute(second);

        Assert.False(dialog.Window.Visible);
        Assert.Equal(0, first.Release());
        Assert.Equal(0, second.Release());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConstructDialogClosesWhenTheConstructingUnitIsGone(bool refresh)
    {
        using UnitMapScope scope = new();
        using MapContainer container = AttachContainer(scope.Map);
        using LocatedUnitList location = new(new MapCoordinate(0, 0, 0)) { Holder = EngineFixture.Engine };
        using Troop troop = new(location) { Holder = EngineFixture.Engine, UnitId = 42 };
        _ = scope.Register(troop);
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        using General general = ui.Add(new General(ui));
        using ConstructDialog dialog = ui.Add(new ConstructDialog(ui));
        DialogControls.Fill(dialog, owner);
        dialog.Window.Hidden += (_, _) => dialog.DlgHide();
        AbilityActivation request = new(null)
        {
            Holder = EngineFixture.Engine,
            UnitId = troop.UnitId,
            AbilityId = AbilityId.Construct,
        };
        dialog.Execute(request);
        Assert.True(dialog.Window.Visible);
        scope.Map.UnitControl.UnregisterUnit(troop);

        if (refresh)
        {
            dialog.UpdateConstructions();
        }
        else
        {
            dialog.SelectConstruction(0);
            dialog.ConstructBtnClick();
        }

        Assert.False(dialog.Window.Visible);
        Assert.Equal(0, request.Release());
    }

    private static MapContainer AttachContainer(GameMap map)
    {
        MapContainer container = new(null) { Holder = EngineFixture.Engine };
        MapLevel level = new(container);
        level.CreateMapFieldList(1, 1);
        container.Map = map;
        container.Width = 1;
        container.Height = 1;
        container.LevelCount = 1;
        map.MapContainer = container;
        IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);
        return container;
    }

    private static string[] Names(ListBox list)
    {
        string[] names = new string[list.Items.Count];
        for (int i = 0; i < names.Length; i++)
        {
            names[i] = list.Items[i];
        }

        return names;
    }

    private static void SetProperty(object target, string name, object value)
    {
        PropertyInfo property = target.GetType().GetProperty(name, bindingAttr: BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(name);
        property.SetValue(target, value);
    }

    private static void SetField(object target, string name, object value)
    {
        FieldInfo field = target.GetType().GetField(name, bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(name);
        field.SetValue(target, value);
    }

    private sealed class CountingUnitSpellCaster(CustomNode? owner) : UnitSpellCaster(owner)
    {
        internal int ReleaseCount { get; private set; }

        public override int Release()
        {
            ReleaseCount++;
            return base.Release();
        }
    }

    private sealed class CountingCosmagicSurgerySpellCaster(CustomNode? owner) : CosmagicSurgerySpellCaster(owner)
    {
        internal int ReleaseCount { get; private set; }

        public override int Release()
        {
            ReleaseCount++;
            return base.Release();
        }
    }

    private sealed class CountingHeroUpgradeEventLog(CustomNode owner) : HeroUpgradeEventLog(owner, holder: EngineFixture.Engine)
    {
        internal int ReleaseCount { get; private set; }

        public override int Release()
        {
            ReleaseCount++;
            return base.Release();
        }
    }

    private sealed class CountingNegotiateRequestEventLog(CustomNode? owner) : NegotiateRequestEventLog(owner, holder: EngineFixture.Engine)
    {
        internal int ReleaseCount { get; private set; }

        public override int Release()
        {
            ReleaseCount++;
            return base.Release();
        }
    }

    private sealed class CountingEnterWizardsTowerEventLog(CustomNode? owner) : EnterWizardsTowerEventLog(owner, holder: EngineFixture.Engine)
    {
        internal int ReleaseCount { get; private set; }

        public override int Release()
        {
            ReleaseCount++;
            return base.Release();
        }
    }

    private sealed class LocatedUnitList(MapCoordinate location) : UnitList(null)
    {
        public override MapCoordinate GetLocation() => location;
    }

    private sealed class PreviewTroop : Troop
    {
        private readonly UnitAlignment _alignment;
        private readonly RecordingImage _preview;

        internal PreviewTroop(UnitAlignment alignment, RecordingImage preview) : base(null)
        {
            Holder = EngineFixture.Engine;
            _alignment = alignment;
            _preview = preview;
        }

        internal int Shows { get; private set; }

        public override UnitAlignment GetAlignment() => _alignment;

        public override LibraryImage GetPreviewImage() => _preview;

        public override int Show(int x, int y, in LockedSurface lockedSurface, in UnitShowInfo info)
        {
            Shows++;
            return 1;
        }
    }

    private sealed class RecordingImage() : LibraryImage(null!)
    {
        internal int Draws { get; private set; }

        public override void Show(int x, int y, in LockedSurface lockedSurface) => Draws++;

        public override void Dispose()
        {
        }
    }
}
