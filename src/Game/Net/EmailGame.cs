// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

namespace Aow.Game.Net;

// { Interface declaration run owned by P5. }
// name. unique local ID. unique ID. security ID. email address. last day (the original leaves the
// day out, an absent member loads as 0, and the emulation switch leaves the day out too)
public sealed class EmailGame(CustomNode? owner) : EngineObject(owner)
{
    // Diplomacy.pas:2462
    public new const int ClassId = 136_960;

    public string Name { get; set; } = "";
    public int UniqueLocalId { get; set; }
    public int UniqueId { get; set; }
    public int SecurityId { get; set; }
    public string EmailAddress { get; set; } = "";

    public int LastDay { get; set; }

    // Diplomacy.pas:2465
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        Name = persister.String("Name", value: Name);
        UniqueLocalId = persister.Int32("UniqueLocalId", value: UniqueLocalId);
        UniqueId = persister.Int32("UniqueId", value: UniqueId);
        EmailAddress = persister.String("EmailAddress", value: EmailAddress);
        SecurityId = persister.Int32("SecurityId", value: SecurityId);
        // A day of 0 is the fallback and is left out. The emulation switch leaves every day out and
        // skips a day that is present (deviations.md section 191).
        bool hasLastDay = persister.PortInt32("LastDay", live: LastDay, loaded: out int lastDay, storeWhen: LastDay != 0);
        if (persister.Loading)
        {
            LastDay = hasLastDay ? lastDay : 0;
        }
    }
}
