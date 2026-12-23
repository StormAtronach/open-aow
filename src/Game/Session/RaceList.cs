#nullable disable warnings
// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Magic;

using Aow.Rtl;

using static Aow.Rtl.DelphiRandom;

namespace Aow.Game.Session;

public class RaceList : ControlStyleNode, IChildList<Race>
{
    // The child in slot index, read as the original reads the list, without a range check.
    // AcceptsChild admits only a Race, so the cast never fails.
    public Race this[int index] => GetChild<Race>(index);

    protected sealed override bool AcceptsChild(EngineObject child) => child is Race;

    int IChildSink<Race>.AddChild(Race child) => AddChild(child);

    // Ability.PAS:367
    public RaceList(CustomNode? owner) : base(owner) => SetControlStyle(ControlStyles.SaveLoad | ControlStyles.FixedChild | ControlStyles.ArrayMode);

    public int RelationOffset { get; set; }

    // Ability.PAS:379
    // A caller passes a race of the map. Another index still reads as null, and a reader that asks
    // for one asks FindRace.
    public Race GetRace(int index) => (index >= 0 && index < Count ? this[index] : null)!;

    /// <summary>The race under the index, or null when the map has none.</summary>
    public Race? FindRace(int index) => GetRace(index);

    // Ability.PAS:385
    public int GetEnabledRaces() => this.Count(static race => race is not null && race.Enabled);

    // Ability.PAS:394
    public int GetRandomRace()
    {
        DelphiList<Race> races = [.. this.Where(static race => race is not null && race.Enabled)];

        int result;
        if (races.Count != 0)
        {
            int random = Random(races.Count);
            result = races.List[random].RaceIndex;
        }
        else
        {
            result = -1;
        }
        return result;
    }

    // Ability.PAS:407
    public void ResetPlayerRelations()
    {
        for (int i = 0, last = Count - 1; i <= last; i++)
        {
            if (GetChild(i) is not null)
            {
                this[i].ResetPlayerRelations();
            }
        }
    }

    // Ability.PAS:415
    public void ResetDefaultRelations()
    {
        for (int i = 0, last = Count - 1; i <= last; i++)
        {
            if (GetChild(i) is not null)
            {
                this[i].ResetDefaultRaceRelations();
            }
        }
    }

    // Ability.PAS:423
    public void Update()
    {
        foreach (CatalogSlot<RaceResource> raceRow in CatalogSequence.Forward<RaceResource>(GetEngine().GamePack.RaceResources))
        {
            int i = raceRow.Slot;
            if (GetEngine().GamePack.RaceResources.GetRaceResource(i) is not null)
            {
                if (GetRace(i) is null)
                {
                    Race race = new(null)
                    {
                        Holder = CreationHolder(),
                        RaceIndex = i.TruncateToSByte()
                    };
                    race.SetArrayOwner(this, index: i);
                    race.SetEnabled(true);
                }
            }
            else
            {
                GetRace(i)?.Dispose();
            }
        }
    }

    // Ability.PAS:373
    // TEObject.ReadWrite is empty. The original ReadWrite bypasses TEControlStyleNode.ReadWrite, and
    // the tree method bypasses ControlStyleNode.PersistFields.
    public override void PersistFields(IPersister persister) => RelationOffset = persister.Int32("RelationOffset", value: RelationOffset);
}
