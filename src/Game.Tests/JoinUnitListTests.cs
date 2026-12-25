using System.Reflection;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.UI.Dialogs;
using Aow.Game.Units;

namespace Aow.Game.Tests;

/// <summary>
/// A join log lists only the units still in play, and the hero join dialog needs its hero in play
/// (issue 507). The original passes the nil of a gone unit to AddUnit and reads the level and the
/// name of a gone hero, and both fault.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class JoinUnitListTests
{
    private static Unit NewUnit(int unitId) => new(null) { Holder = EngineFixture.Engine, UnitId = unitId, Player = PlayerId.Independent };

    private static List<Troop?> Listed(UnitUserList units) => [.. Enumerable.Range(0, count: units.GetCount()).Select(units.GetUnit)];

    [Fact]
    public void AGoneUnitIsSkippedWithItsSelectionBit()
    {
        using UnitMapScope scope = new();
        Unit first = scope.Register(NewUnit(21));
        Unit third = scope.Register(NewUnit(23));
        Unit fourth = scope.Register(NewUnit(24));
        // Unit 22 left play after the log was set up. It and unit 23 are selected.
        JoinEventLog log = new(null, holder: EngineFixture.Engine) { Selection = 0b0110 };
        log.UnitIds.AddRange([21, 22, 23, 24]);
        using UnitUserList units = new(null) { Holder = EngineFixture.Engine };

        int selection = log.ListJoinUnits(units);

        Assert.Equal([first, third, fourth], Listed(units));
        // Unit 23 moves to slot 1 and keeps its bit there. Units 21 and 24 stay unselected.
        Assert.Equal(0b010, selection);
    }

    // A dead hero keeps its id.
    [Fact]
    public void ADeadHeroIsSkippedWithItsSelectionBit()
    {
        using UnitMapScope scope = new();
        Unit first = scope.Register(NewUnit(21));
        Hero second = scope.Register(new Hero(null) { Holder = EngineFixture.Engine, UnitId = 22, Player = PlayerId.Independent });
        JoinEventLog log = new(null, holder: EngineFixture.Engine) { Selection = 0b0011 };
        log.UnitIds.AddRange([21, 22]);
        second.UnitStatus |= UnitStatuses.Killed;
        using UnitUserList units = new(null) { Holder = EngineFixture.Engine };

        int selection = log.ListJoinUnits(units);

        Assert.Equal([first], Listed(units));
        Assert.Equal(0b0001, selection);
        Assert.True(log.HasUnitInPlay());
    }

    [Fact]
    public void WithEveryUnitInPlayTheSelectionIsTheStoredOne()
    {
        using UnitMapScope scope = new();
        Unit first = scope.Register(NewUnit(21));
        Unit second = scope.Register(NewUnit(22));
        JoinEventLog log = new(null, holder: EngineFixture.Engine) { Selection = 0xFF };
        log.UnitIds.AddRange([21, 22]);
        using UnitUserList units = new(null) { Holder = EngineFixture.Engine };

        int selection = log.ListJoinUnits(units);

        Assert.Equal([first, second], Listed(units));
        Assert.Equal(0xFF, selection);
    }

    [Fact]
    public void AHeroJoinWithItsHeroGoneHidesTheDialog()
    {
        using UnitMapScope scope = new();
        using Component owner = new(null);
        using HeroJoinDialog dialog = HeroDialog(new HeroJoinEventLog(null, holder: EngineFixture.Engine) { FirstUnitId = 31 }, owner: owner);
        dialog.Window.Visible = true;

        HeroJoinDialog.UpdateHeroJoin(dialog);

        Assert.False(dialog.Window.Visible);
        Assert.False(dialog.ValidateJoin());
    }

    [Fact]
    public void AHeroJoinWithItsHeroInPlayIsValid()
    {
        using UnitMapScope scope = new();
        _ = scope.Register(new Hero(null) { Holder = EngineFixture.Engine, UnitId = 31, Player = PlayerId.Independent });
        using Component owner = new(null);
        using HeroJoinDialog dialog = HeroDialog(new HeroJoinEventLog(null, holder: EngineFixture.Engine) { FirstUnitId = 31 }, owner: owner);
        dialog.Window.Visible = true;

        Assert.True(dialog.ValidateJoin());
        Assert.True(dialog.Window.Visible);
    }

    private static HeroJoinDialog HeroDialog(JoinEventLog log, Component owner)
    {
        HeroJoinDialog dialog = new(new UIContext(EngineFixture.Engine));
        DialogControls.Fill(dialog, owner: owner);
        dialog.HeroJoinDialogCreate();
        PropertyInfo property = typeof(HeroJoinDialog).GetProperty("JoinEvent", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The join event property is missing.");
        property.SetValue(dialog, value: log);
        return dialog;
    }
}
