using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;

using Aow.Rtl;

namespace Aow.Game.World.Structures;

// Production id 2: research unit production Index.
public sealed record ResearchSpell(int Index) : ProductionOrder
{
    public const int Kind = 2;

    public override (int Kind, int Parameter, int GroupId) ToFields() => (Kind, Index, 0);

    public override CityAction CityAction => CityAction.Research;

    public override int? UnitProductionIndex => Index;

    public override string Name(ProductionControl control)
    {
        UnitProduction production = control.UnitProductions.GetItem(Index);
        if (production is null)
        {
            return AbilityRules.TranslateResourceString(control.GetEngine(), S: GameTables.UnknownText);
        }

        string unitName = control.GetEngine().GamePack.UnitResources.GetUnitResource(production.UnitIndex).GetUnitName();
        return AbilityRules.Format(AbilityRules.TranslateResourceString(control.GetEngine(), S: GameText.InstallFormat), arguments: [unitName]);
    }

    public override string NameProgressive(ProductionControl control)
    {
        UnitProduction production = control.UnitProductions.GetItem(Index);
        if (production is null)
        {
            return AbilityRules.TranslateResourceString(control.GetEngine(), S: GameTables.UnknownText);
        }

        string unitName = control.GetEngine().GamePack.UnitResources.GetUnitResource(production.UnitIndex).GetUnitName();
        return AbilityRules.Format(AbilityRules.TranslateResourceString(control.GetEngine(), S: s_installingFormat), arguments: [unitName]);
    }

    public override bool CanExecute(ProductionControl control, ref string reason)
    {
        Waiting(control, ref reason);
        Player players = control.GetEngine().StrategicMap.Players.GetPlayers(control.GetPlayer());
        if (control.UnitResearchGold(Index) <= players.Gems)
        {
            return true;
        }

        reason = AbilityRules.TranslateResourceString(control.GetEngine(), S: GameText.NotEnoughGoldText);
        return false;
    }

    public override void Execute(ProductionControl control)
    {
        ProductionSettings settings = control.Settings;
        settings.Clear();
        settings.UnitProductionIndex = Index;
        settings.Gold = control.UnitResearchGold(Index);
        settings.Mana = 0;
        settings.TurnsTotal = CountDomain.FitTurn(control.UnitResearchTime(Index));
        settings.Player = control.GetPlayer();
        settings.TurnsLeft = settings.TurnsTotal;
        Pay(control);
        control.Status = ProductionControlStatus.Producing;
    }

    public override void Complete(ProductionControl control, PlayerId player)
    {
        control.UnitResearched();
        control.Settings.Clear();
        control.ProductionDone();
    }

    public override bool Loopable(ProductionControl control) => false;

    public override int ActivityImage(City city) => 5;

    public override int? CitySequence(City city, int row) => -1;

    public override string RealmActivity(City city) => "5";

    public override void ActivityLines(ProductionControl control, DelphiStringCollection lines)
    {
        // The screens draw the running order, and its index names a production of the control.
        Unit unit = control.CreateUnitProduction(Index)!;
        _ = lines.Add(AbilityRules.TranslateResourceString(control.GetEngine(), S: s_installingText));
        _ = lines.Add(unit.GetName());
        unit.Dispose();
    }

    private static readonly string s_installingText = "Installing";
    private static readonly string s_installingFormat = "Installing %s";
}
