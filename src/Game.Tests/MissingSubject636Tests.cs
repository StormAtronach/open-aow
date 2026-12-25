using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Game.UI.Windows;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using Aow.Game.World.Terrain;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 636: a spell, an action or a window whose unit, place or picture is missing is refused, does nothing or
/// closes (deviations.md sections 140 to 142). The original reads the missing value and faults.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class MissingSubject636Tests
{
    private const int CasterId = 42;
    private const int TargetId = 43;

    // The setters are private, so the property comes from the class that declares it.
    private static void SetProperty<T>(T target, string name, object? value) where T : class
        => (typeof(T).GetProperty(name) ?? throw new InvalidOperationException(name)).SetValue(target, value);

    private static Hero NewHero(UnitMapScope scope, int id) => scope.Register(new Hero(null)
    {
        Holder = EngineFixture.Engine,
        UnitId = id,
        Player = PlayerId.Player1,
        HeroName = $"hero{id}",
        HeroResource = new HeroResource(null) { Holder = EngineFixture.Engine },
    });

    // A dead hero keeps its id and has no player. A dead unit has no id any more.
    private static void EndUnit(UnitMapScope scope, Troop troop, bool staysListed)
    {
        if (staysListed)
        {
            troop.UnitStatus |= UnitStatuses.Killed;
            troop.SetPlayer(null);
        }
        else
        {
            scope.Map.UnitControl.UnregisterUnit(troop);
        }
    }

    // One pass of the display loop over one window.
    private static void UpdateWindow(BaseWindow window)
    {
        window.Valid = true;
        window.Sized = true;
        window.Aligned = true;
        window.Update();
    }

    private static void ClosesAtItsUpdate(BaseWindow window, Action endSubject)
    {
        UpdateWindow(window);
        Assert.True(window.Visible);

        endSubject();
        UpdateWindow(window);

        Assert.False(window.Visible);
    }

    [InstalledManifestTheory(playedSave: true)]
    [InlineData("CallHero")]
    [InlineData("AnimateHero")]
    [InlineData("ResurrectHero")]
    public void AHeroSpellWithoutRoomIsRefusedAndCostsNothing(string spellName)
    {
        using InvariantFlowTests.InstalledSession session = new();
        StrategicMap map = session.Map;
        Spell spell = map.GetEngine().GamePack.SpellControl[SpellId.FromName(spellName)!.Value];
        Hero caster = map.Players.GetPlayers(PlayerId.Player1).Leader!;
        map.SeatedPlayer = PlayerId.Player1;
        for (int i = map.HeroControl.GetCount() - 1; i >= 0; i--)
        {
            Hero listed = map.HeroControl[i];
            if (listed != caster && listed is not Leader)
            {
                listed.Killed();
            }
        }

        // One of these comes. The random generator of the map takes it.
        Hero[] heroes = [.. Enumerable.Range(0, count: map.HeroControl.GetCount()).Select(index => map.HeroControl[index]).Where(listed => listed != caster && listed is not Leader)];
        SetProperty(map.Players.GetPlayers(PlayerId.Player1), name: nameof(Player.BaseHeroJoinLevel), value: 100);
        if (spellName == "CallHero")
        {
            heroes[0].Resurrect();
        }

        // A played turn is synchronized. The logbook refuses an event on a map that is not.
        map.SynchronizeBegin();
        List<string> shown = [];
        map.ShowingMessage += (_, e) => shown.Add(e.Info.Text);
        MapCoordinate location = caster.GetLocation();
        MapLevel level = map.MapContainer.GetMapLevel(location.MapLevel);
        List<(MapField Field, int Terrain)> terrains = [];
        for (int y = 0; y < level.Height; y++)
        {
            for (int x = 0; x < level.Width; x++)
            {
                MapField field = level.GetField(x, y);
                terrains.Add((field, field.TerrainNumber));
                field.SetTerrain(TerrainType.Border);
            }
        }

        PlayerMagicControl magic = map.Players.GetPlayers(PlayerId.Player1).MagicControl;
        magic.SetMana(1_000);
        SpellTokenEvent spellEvent = new(null) { Holder = map.GetEngine() };
        spellEvent.Initialize(spell.SpellId, playerIndex: PlayerId.Player1, sourceId: caster.UnitId, mana: spell.BaseManaCost);
        string reason = "";

        Assert.False(spell.CanActivate(caster, messageText: ref reason));
        Assert.Equal("No nearby summon location found", reason);
        Assert.False(spell.ExecuteTokenEvent(spellEvent, source: caster, executeCount: 20));

        Assert.Equal(["No nearby summon location found"], shown);
        Assert.Equal(1_000, actual: magic.Mana);
        Assert.All(heroes, static hero => Assert.Null(hero.Owner));
        Assert.Equal(spellName != "CallHero", actual: heroes[0].UnitStatus.Contains(UnitStatuses.Killed));

        foreach ((MapField field, int terrain) in terrains)
        {
            field.SetTerrain(TerrainType.FromOriginal(terrain));
        }

        reason = "";
        Assert.True(spell.CanActivate(caster, messageText: ref reason));
        Assert.False(spell.ExecuteTokenEvent(spellEvent, source: caster, executeCount: 20));

        _ = Assert.Single(heroes, static hero => hero.Owner is Army && !hero.UnitStatus.Contains(UnitStatuses.Killed));
        Assert.Equal(1_000 - spell.BaseManaCost, magic.Mana);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AHealingOrDispelWindowWithoutItsCasterSelectsNothing(bool staysListed)
    {
        using UnitMapScope scope = new();
        Hero caster = NewHero(scope, id: CasterId);
        Hero target = NewHero(scope, id: TargetId);
        UnitUserList units = new(null) { Holder = EngineFixture.Engine };
        _ = units.AddUnit(target);
        UnitSelector[] selectors = [new HealingUnitSelector(EngineFixture.Engine), new DispelMagicAbilityUnitSelector(EngineFixture.Engine)];
        foreach (UnitSelector selector in selectors)
        {
            selector.Setup(caster, units: units.Units);
            SetProperty(selector, name: nameof(UnitSelector.Selection), value: 1);
        }

        EndUnit(scope, troop: caster, staysListed: staysListed);

        Assert.All(selectors, static selector => Assert.False(selector.Select()));
        foreach (UnitSelector selector in selectors)
        {
            selector.Units.Clear();
        }

        units.Clear();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AUnitSelectionWindowClosesWithoutItsCaster(bool staysListed, bool clicks)
    {
        using UnitMapScope scope = new();
        Hero caster = NewHero(scope, id: CasterId);
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        using General general = ui.Add(new General(ui));
        UnitSelectionDialog dialog = ui.Add(new UnitSelectionDialog(ui));
        DialogControls.Fill(dialog, owner);
        dialog.Window.Hidden += (_, _) => dialog.DlgHide();
        HealingUnitSelector selector = new(EngineFixture.Engine);
        UnitUserList none = new(null) { Holder = EngineFixture.Engine };
        selector.Setup(caster, units: none.Units);
        UnitSelectionActivation request = new(null) { Holder = EngineFixture.Engine, UnitId = CasterId };
        request.SetUnitSelector(selector);
        dialog.Execute(request);
        SetProperty<UnitSelector>(selector, name: nameof(UnitSelector.Selection), value: 1);

        ClosesWhenGone(dialog.Window, endSubject: () => EndUnit(scope, troop: caster, staysListed: staysListed), click: clicks ? dialog.SelectBtnClick : null);
        Assert.Null(dialog.EventOrNull);
    }

    private static void ClosesWhenGone(BaseWindow window, Action endSubject, Action? click)
    {
        if (click is null)
        {
            ClosesAtItsUpdate(window, endSubject: endSubject);
            return;
        }

        Assert.True(window.Visible);
        endSubject();
        click();
        Assert.False(window.Visible);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ADisjunctionWindowClosesWithoutItsCaster(bool staysListed, bool clicks)
    {
        using UnitMapScope scope = new();
        Hero caster = NewHero(scope, id: CasterId);
        GlobalEnchantment enchantment = new(null) { Holder = EngineFixture.Engine, EnchantmentId = 7, EnchantmentType = GlobalEnchantmentType.Flood };
        _ = scope.Map.GlobalMagicControl.Enchantments.AddChild(enchantment);
        DisjunctionSpellCaster spellCaster = new(null) { Holder = EngineFixture.Engine, CasterSourceId = CasterId, EnchantmentId = 7 };
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        General general = ui.Add(new General(ui));
        general.Manager = new WindowManager(owner);
        DisjunctionDialog dialog = ui.Add(new DisjunctionDialog(ui));
        DialogControls.Fill(dialog, owner);
        SpellControl spells = EngineFixture.Engine.GamePack.SpellControl;
        Disjunction? added = null;
        if (spells[SpellId.Disjunction] is null)
        {
            added = new Disjunction(null, holder: EngineFixture.Engine);
            spells.RegisterSpell(added);
        }

        try
        {
            dialog.Execute(spellCaster);

            ClosesWhenGone(dialog.Window, endSubject: () => EndUnit(scope, troop: caster, staysListed: staysListed), click: clicks ? dialog.CastBtnClick : null);
        }
        finally
        {
            if (added is not null)
            {
                spells.UnregisterSpell(added);
            }
        }

        // The slider and the list ask the caster for its mana and its place.
        Assert.False(spellCaster.GetEnoughMana());
        Assert.Null(spellCaster.Source);
    }

    [Theory]
    [InlineData(CasterId, false)]
    [InlineData(TargetId, true)]
    public void ACosmagicSurgeryWindowClosesWithoutItsCasterOrItsTarget(int goneId, bool clicks)
    {
        using UnitMapScope scope = new();
        Hero caster = NewHero(scope, id: CasterId);
        Hero target = NewHero(scope, id: TargetId);
        CosmagicSurgerySpellCaster spellCaster = new(null) { Holder = EngineFixture.Engine, CasterSourceId = CasterId, TargetUnitId = TargetId };
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        using General general = ui.Add(new General(ui));
        CosmagicSurgeryDialog dialog = ui.Add(new CosmagicSurgeryDialog(ui));
        DialogControls.Fill(dialog, owner);
        dialog.Execute(spellCaster);

        ClosesWhenGone(dialog.Window, endSubject: () => EndUnit(scope, troop: goneId == CasterId ? caster : target, staysListed: true), click: clicks ? dialog.CastBtnClick : null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheUnitWindowClosesWithoutItsUnit(bool clicks)
    {
        using UnitMapScope scope = new();
        Hero hero = NewHero(scope, id: CasterId);
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        using General general = ui.Add(new General(ui));
        UnitWindow dialog = ui.Add(new UnitWindow(ui));
        DialogControls.Fill(dialog, owner);
        dialog.UnitWindowCreate();
        general.SelectedUnit = hero;
        dialog.MainWindow.Visible = true;

        ClosesWhenGone(dialog.MainWindow, endSubject: () => EndUnit(scope, troop: hero, staysListed: true), click: clicks ? dialog.UseAbility : null);
        Assert.Null(general.SelectedUnit);
        dialog.T1AbilityLBChange(dialog.AbilityAbilityList);
        Assert.False(dialog.AbilityUseButton.Visible);
    }

    [Fact]
    public void ACommandedUnitWithoutItsDataIsSetFree()
    {
        using GamePack pack = GamePack.Create(null, holder: EngineFixture.Engine);
        using IDisposable packScope = EngineFixture.UsePack(pack);
        CharmAbility ability = new(null, holder: EngineFixture.Engine);
        pack.AbilityControl.RegisterAbility(ability);
        pack.AbilityControl.RegisterAbility(new CharmedAbility(null, holder: EngineFixture.Engine));
        using UnitMapScope scope = new();
        Battle battle = new(null) { Holder = EngineFixture.Engine };
        Hero troop = NewHero(scope, id: CasterId);
        troop.SetAbilitySet(AbilityId.Charmed, value: 1);
        FastBattleUnit unit = new(battle.CombatData.CombatObjects) { Combat = battle, Id = 1 };
        unit.SetUnit(troop);
        Assert.True(troop.GetAbilityEnabled(AbilityId.Charmed));

        ability.Uncommand(unit);

        Assert.False(troop.GetAbilityEnabled(AbilityId.Charmed));
        unit.SetUnit(null);
    }

    [Fact]
    public void AHeroOrderForAMissingHeroDoesNothing()
    {
        using UnitMapScope scope = new();
        HeroUpdateTokenEvent order = new(null) { Holder = EngineFixture.Engine, UnitId = CasterId, Mode = HeroUpdateTokenEventMode.CancelCasting };

        Assert.Equal(ExecuteResult.Done, actual: order.Execute(null));
    }

    [Fact]
    public void AnEnchantmentWithoutItsUnitHasAName()
    {
        using UnitMapScope scope = new();
        CosmagicSurgeryEnchantment enchantment = new(null) { Holder = EngineFixture.Engine, UnitId = CasterId };

        Assert.StartsWith("Cosmagic Surgery", actualString: enchantment.GetName());
    }

    [Fact]
    public void AnEnchantmentOfAPlayerWithoutALeaderHasAnUnknownSource()
    {
        using UnitMapScope scope = new();
        scope.Map.Players.GetPlayers(PlayerId.Player1).Leader = null;
        UnitEnchantmentAbility ability = new(null, holder: EngineFixture.Engine, abilityId: AbilityId.Blessed);
        Hero target = NewHero(scope, id: TargetId);
        UnitEnchantment enchantment = new(null) { Holder = EngineFixture.Engine, UnitId = CasterId };
        enchantment.SetSource(PlayerId.Player1);
        target.AddAbilityData(new UnitEnchantmentAbilityData(null) { Holder = EngineFixture.Engine, EnchantmentAbilityId = (ushort)AbilityId.Blessed.Value, Enchantment = enchantment });

        Assert.Equal("Unknown", actual: ability.GetSourceName(target));
    }

    [Fact]
    public void AResourceWithoutALibraryHasNoImage()
    {
        Assert.Null(new FaceResource(null) { Holder = EngineFixture.Engine }.GetCellImage());
        Assert.Null(new ItemGraphics(null) { Holder = EngineFixture.Engine }.GetCellImage());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACropWithoutAFarmLetsTheTurnEnd(bool hasFarm)
    {
        using UnitMapScope scope = new();
        MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = scope.Map, Width = 3, Height = 3, LevelCount = 1 };
        MapLevel level = new(container);
        level.CreateMapFieldList(3, height: 3);
        scope.Map.MapContainer = container;
        IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);
        MapField field = level.GetField(1, 1);
        field.SetTerrain(TerrainType.Grass);
        ArmyHexSprite sprite = new(null) { Holder = EngineFixture.Engine };
        sprite.Army.SetPlayer(PlayerId.Player1);
        sprite.SetOwnerWithoutNotify(field);
        _ = field.AddHexSprite(sprite, hexNumber: 0);
        Crop crop = new(null) { Holder = EngineFixture.Engine };
        crop.SetOwnerWithoutNotify(field);
        if (hasFarm)
        {
            Farm farm = new(null) { Holder = EngineFixture.Engine };
            SetProperty(crop, name: nameof(Crop.CropOwner), value: farm);
        }

        crop.EndTurnAfterChildren(PlayerId.Player1);

        Assert.Equal(hasFarm, actual: crop.CropOwner is not null);
    }
}
