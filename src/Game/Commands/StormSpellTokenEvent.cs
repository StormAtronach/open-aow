// Translated from Storms.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Draw.Animations;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.World.Map;

namespace Aow.Game.Commands;

// storm, X, Y, layer
public class StormSpellTokenEvent(CustomNode? owner) : SpellTokenEvent(owner)
{

    // Storms.pas:730
    public new const int ClassId = 135_937;

    private Storm? _storm;

    public MapCoordinate Location { get; set; }

    // Storms.pas:735
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        Location = persister.Coordinate(name: "Location", value: Location, width: CoordinateWidth.Byte);
    }

    // Storms.pas:743
    public override bool Process(Troop source, int executeCount)
    {
        _ = base.Process(source, executeCount);
        if (executeCount == 0)
        {
            _storm = GetEngine().GamePack.SpellControl.GetSpell<StormSpell>(SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))).CreateStorm();
            _storm.InitializeStorm(source.Player, Location.X, Location.Y, mapLevel: Location.MapLevel);
            GetEngine().GamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].CastingDone(source, mana: EventMana);
        }
        // The first run of Process creates the storm, and the last one ends the event with it.
        if (!_storm!.UpdateStorm())
        {
            _storm.FinalizeStorm();
            _storm.Dispose();
            _storm = null;
            return false;
        }
        else
        {
            return true;
        }
    }
}
