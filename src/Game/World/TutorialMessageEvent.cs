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

// Message
public class TutorialMessageEvent(CustomNode? owner) : FlagEvent(owner)
{

    // FlagEvents.pas:245
    public new const int ClassId = 132_459;

    private readonly DelphiStringList _message = [];

    // FlagEvents.pas:239
    public override void Dispose() => base.Dispose();

    // FlagEvents.pas:250
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        persister.Lines(name: "Message", lines: _message);
    }

    // FlagEvents.pas:256
    public override bool Trigger(PlayerId? player)
    {
        if (GetEngine().StrategicMap.SeatedPlayer == player)
        {
            // The initialize step below sets it.
            StrategicMap strategicMap = null!;
            TutorialMessageEventLog log = RefCountedInitialization.Run(
                () => new TutorialMessageEventLog(null, holder: CreationHolder()),
                initialize: built =>
                {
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

        // FlagEvents.pas:269
        public new const int ClassId = 132_460;

        // FlagEvents.pas:279
        public override int ResourceUserClassId() => TutorialMessageEvent.ClassId;

        // FlagEvents.pas:274
        public override string ResourceEditName() => AbilityRules.TranslateResourceString(GetEngine(), S: s_tutorialMessageEventText);

        private static readonly string s_tutorialMessageEventText = "Tutorial Message Event";

    }
}
