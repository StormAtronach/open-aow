// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;

using Aow.Game.World.Map;

namespace Aow.Game.Events;

// (unit ID, spell ID)
public class SpellCastEventLog(CustomNode? owner, EngineObject holder) : EventLog(owner, holder: holder)
{
    public new const int ClassId = 131_823;

    public int UnitId { get; set; }
    public SpellId? SpellId { get; set; } = null;

    // Spells.PAS:837
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        UnitId = persister.Int32("UnitId", value: UnitId);
        SpellId = persister.OptionalId("SpellId", value: SpellId, width: IdWidth.Int32, fallback: 0);
    }

    // Spells.PAS:855
    public override string GetText()
    {
        Spell spell = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.FromInt32(SpellIdExtensions.ToOriginal(SpellId))];
        return AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_castingReadyFormat), arguments: [spell.SpellName]);
    }

    // Spells.PAS:818
    public override bool Execute(bool immediate, ExecuteTrigger trigger, ExecuteDoneEvent? done)
    {
        bool show = trigger == ExecuteTrigger.User;
        show = show || (GetEngine().StrategicMap.PlayMode == PlayMode.Turn && GetEngine().Registry.GetClassicWindowPopupEvents().Contains(WindowPopupEvents.SpellReady));
        show = show || (GetEngine().StrategicMap.PlayMode == PlayMode.Simultaneous && GetEngine().Registry.GetSimultaneousWindowPopupEvents().Contains(WindowPopupEvents.SpellReady));
        if (show)
        {
            Hero? hero = GetEngine().StrategicMap.UnitControl.FindUnitInPlay<Hero>(UnitId);
            if (hero is not null && hero.CastingSpellId == SpellId && hero.CastingReady())
            {
                string reason = "";
                _ = GetEngine().GamePack.AbilityControl[AbilityId.SpellCasting].Activate(hero, ref reason);
            }
        }

        return false;
    }

    // Spells.PAS:843
    public override void ViewLocation()
    {
        Troop? troop = GetEngine().StrategicMap.UnitControl.FindUnit(UnitId);
        if (troop is not null)
        {
            MapCoordinate location = troop.GetLocation();
            int x = location.X;
            int y = location.Y;
            int mapLevel = location.MapLevel;
            // A dead hero keeps its id and has no place.
            if (x != -1)
            {
                CenterViewTo(x, y, mapLevel);
            }
        }
    }

    private static readonly string s_castingReadyFormat = "%s ready";

}
