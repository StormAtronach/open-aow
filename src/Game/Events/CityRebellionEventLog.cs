#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from City.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Magic.Abilities;

using Aow.Game.Session;

using Aow.Game.World.Map;

using Aow.Rtl;

namespace Aow.Game.Events;

// Location, CityName
public partial class CityRebellionEventLog(CustomNode? owner, EngineObject holder) : EventLog(owner, holder: holder)
{

    // City.pas:2675
    public new const int ClassId = 131_346;

    public MapCoordinate Location { get; set; }
    public string CityName { get; set; } = "";

    // City.pas:2680
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        Location = persister.Coordinate(name: "Location", value: Location, width: CoordinateWidth.Int32);
        CityName = persister.String("CityName", value: CityName);
    }

    // City.pas:2689
    public override string GetText() => DelphiFormat.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_cityRebellionFormat), args: [CityName]);

    // City.pas:2699
    public override bool Execute(bool immediate, ExecuteTrigger trigger, ExecuteDoneEvent done)
    {
        bool showEvent = trigger == ExecuteTrigger.User;
        showEvent = showEvent || (GetEngine().StrategicMap.PlayMode == PlayMode.Turn && GetEngine().Registry.GetClassicWindowPopupEvents().Contains(WindowPopupEvents.Rebellion));
        showEvent = showEvent || (GetEngine().StrategicMap.PlayMode == PlayMode.Simultaneous && GetEngine().Registry.GetSimultaneousWindowPopupEvents().Contains(WindowPopupEvents.Rebellion));
        return showEvent && base.Execute(immediate, trigger, done);
    }

    // City.pas:2694
    public override void ViewLocation() => CenterViewTo(Location.X, Location.Y, mapLevel: Location.MapLevel);

    private static readonly string s_cityRebellionFormat = "%s rebelled";

}
