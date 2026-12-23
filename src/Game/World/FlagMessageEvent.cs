// Translated from FlagEvents.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Combat;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.World;

// HelpFileName, Message
public class FlagMessageEvent(CustomNode? owner) : FlagEvent(owner)
{

    // FlagEvents.pas:192
    public new const int ClassId = 132_461;

    private string _helpFileName = "";
    private readonly DelphiStringList _message = [];

    // FlagEvents.pas:186
    public override void Dispose() => base.Dispose();

    // FlagEvents.pas:197
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        persister.Lines(name: "Message", lines: _message);
        _helpFileName = persister.String("HelpFileName", value: _helpFileName);
    }

    // FlagEvents.pas:204. The seated player check reads the creator engine's map to match the
    // log destination below (issue 335, second-engine ownership).
    public override bool Trigger(PlayerId? player)
    {
        if (GetEngine().StrategicMap.SeatedPlayer == player)
        {
            // The initialize step below sets it.
            StrategicMap strategicMap = null!;
            FlagMessageEventLog log = RefCountedInitialization.Run(
                () => new FlagMessageEventLog(null, holder: CreationHolder()),
                initialize: built =>
                {
                    built.HelpFileName = _helpFileName;
                    string text = _message.Text;
                    built.Message.Text = text;
                    // The built reads the day and player of its creator engine, so it lands on that engine's map too.
                    strategicMap = GetEngine().StrategicMap;
                });
            RefCountedInitialization.HandOffAndRelease(log, handOff: () => strategicMap.TriggerExecuteEventLog(log, immediate: TriggerMode == FlagEventTriggerMode.Instant, done: null));
        }

        return true;
    }

    public new class Resource(CustomNode? owner) : FlagEventResource(owner)
    {

        // FlagEvents.pas:218
        public new const int ClassId = 132_462;

        // FlagEvents.pas:228
        public override int ResourceUserClassId() => FlagMessageEvent.ClassId;

        // FlagEvents.pas:223
        public override string ResourceEditName() => AbilityRules.TranslateResourceString(GetEngine(), S: s_flagMessageEventText);

        private static readonly string s_flagMessageEventText = "Flag Message Event";

    }
}
