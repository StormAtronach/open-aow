
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Rtl.Host;

namespace Aow.Game.World.Structures;

// Production id 10: trade for a turn, in a city or a production place. TurnsTotal is 1 for a
// queued trade and -1 for the default one (City.pas:1475, PrdPlace.pas:511). Both controls
// trade alike, a power node names it after the power it channels.
public sealed record Trade(int TurnsTotal) : ProductionOrder
{
    public const int Kind = 10;

    public override (int Kind, int Parameter, int GroupId) ToFields() => (Kind, TurnsTotal, 0);

    public override CityAction CityAction => CityAction.Trade;

    public override string Name(ProductionControl control) => control.MagicSphere() != MagicSphere.None
        ? AbilityRules.TranslateResourceString(control.GetEngine(), S: GenerateExtraPowerText)
        : AbilityRules.TranslateResourceString(control.GetEngine(), S: GameText.ProduceMerchandiseText);

    public override string NameProgressive(ProductionControl control) => control.MagicSphere() != MagicSphere.None
        ? AbilityRules.TranslateResourceString(control.GetEngine(), S: GameText.GeneratingExtraPowerText)
        : AbilityRules.TranslateResourceString(control.GetEngine(), S: GameText.ProducingMerchandiseText);

    public override bool CanExecute(ProductionControl control, ref string reason) => true;

    public override void Executed(ProductionControl control)
    {
        control.Settings.TurnsTotal = CountDomain.FitTurn(TurnsTotal);
        control.Settings.TurnsLeft = 1;
        control.Settings.Player = control.GetPlayer();
        // Trade pays no gold and no mana, so it writes 0. The original leaves the stored price.
        // An idle control from an older save still holds a price this order did not pay.
        if (!GateSwitches.EmulateOriginalBugs)
        {
            control.Settings.Gold = 0;
            control.Settings.Mana = 0;
        }

        control.Status = ProductionControlStatus.Producing;
    }

    public override void Cancel(ProductionControl control)
    {
        // Trade pays no gold and no mana, so a cancel writes 0 before the refund.
        // A running trade from an older save still holds a price this order did not pay.
        if (!GateSwitches.EmulateOriginalBugs)
        {
            control.Settings.Gold = 0;
            control.Settings.Mana = 0;
        }
    }

    public override void Completed(ProductionControl control) => control.ProductionDone();

    public override int ActivityImage(ProductionPlace place) => place.GetMagicSphere() != MagicSphere.None ? 48 : 47;

    internal static string GenerateExtraPowerText { get; } = "Generate Extra Power";
}
