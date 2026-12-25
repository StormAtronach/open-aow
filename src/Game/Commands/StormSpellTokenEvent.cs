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

    // The storm of an event that leaves before the last frame ends with the event.
    public override void Dispose()
    {
        EndStorm();
        base.Dispose();
    }

    // Storms.pas:743
    // The game catches a failure of the event and goes on, so the storm ends first (deviations.md section 180).
    public override bool Process(Troop source, int executeCount)
    {
        try
        {
            return ProcessStorm(source, executeCount: executeCount);
        }
        catch
        {
            EndStorm();
            throw;
        }
    }

    private void EndStorm()
    {
        Storm? storm = _storm;
        _storm = null;
        storm?.Dispose();
    }

    private bool ProcessStorm(Troop source, int executeCount)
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
            EndStorm();
            return false;
        }
        else
        {
            return true;
        }
    }
}
