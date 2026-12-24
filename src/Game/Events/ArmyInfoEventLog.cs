// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Rtl;

namespace Aow.Game.Events;

// ArmyView. Selection. Messages. Title. Text. Description. Triggers
public partial class ArmyInfoEventLog : EventLog
{
    // Army.PAS:255
    public ArmyInfoEventLog(CustomNode? owner, EngineObject holder) : base(owner, holder: holder)
    {
        try
        {
            Messages = new DelphiStringList();
            ArmyView = new ArmyView(null) { Holder = CreationHolder() };
            Triggers = DefaultTriggers;
        }
        catch
        {
            RefCountedInitialization.ReleaseOnFailure(this);
            throw;
        }
    }

    public new const int ClassId = 131_817;

    private const ExecuteTriggers DefaultTriggers = ExecuteTriggers.Event | ExecuteTriggers.User | ExecuteTriggers.NewTurn;

    public ArmyView ArmyView { get; }

    public int Selection { get; set; }

    public DelphiStringCollection Messages { get; }

    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    public string Description { get; set; } = "";

    /// <summary>
    /// The occasions that open the window of this log. The original stored no triggers, so the copy that
    /// each player's logbook receives and a loaded log opened on every one (deviations.md section 161).
    /// </summary>
    public ExecuteTriggers Triggers { get; set; }

    // Army.PAS:263
    public override void Dispose()
    {
        // A log whose constructor threw is released half built, so this test is live.
        ArmyView?.Dispose();
        base.Dispose();
    }

    // Army.PAS:273
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        persister.Object("ArmyView", objectValue: ArmyView);
        persister.Lines(name: "Messages", lines: Messages);
        Selection = persister.RawByte("Selection", value: Selection.TruncateToByte());
        Title = persister.String("Title", value: Title);
        Text = persister.String("Text", value: Text);
        Description = persister.String("Description", value: Description);
        bool hasTriggers = persister.PortSet("Triggers", live: Triggers, loaded: out ExecuteTriggers triggers, storeWhen: Triggers != DefaultTriggers);
        if (persister.Loading)
        {
            Triggers = hasTriggers ? triggers : DefaultTriggers;
        }
    }

    // Army.PAS:287
    public override string GetText() => Text;

    // Army.PAS:297
    public override bool Execute(bool immediate, ExecuteTrigger trigger, ExecuteDoneEvent? done)
    {
        if (Triggers.Contains(trigger.ToFlag()))
        {
            switch (trigger)
            {
                case ExecuteTrigger.User:
                    GetEngine().StrategicMap.TriggerExecuteEventLog(this, immediate: false, done);
                    return true;
                case ExecuteTrigger.NewTurn:
                    if (GetEngine().StrategicMap.SeatedPlayer == Player || GetEngine().StrategicMap.SeatedPlayer == ArmyView.Player)
                    {
                        GetEngine().StrategicMap.TriggerExecuteEventLog(this, immediate: false, done);
                        return true;
                    }

                    break;
                case ExecuteTrigger.Event:
                    if (GetEngine().StrategicMap.ConnectionType == PlayerConnectionType.Local && (GetEngine().StrategicMap.SeatedPlayer == Player || GetEngine().StrategicMap.SeatedPlayer == ArmyView.Player))
                    {
                        GetEngine().StrategicMap.TriggerExecuteEventLog(this, immediate: false, done);
                        return true;
                    }
                    else
                    {
                        _ = AudioPlayback.PlaySample("SFX\\EVENTS\\NEWEVENT.WAV");
                    }

                    break;
                default:
                    break;
            }
        }

        return false;
    }

    // Army.PAS:290
    public override void ViewLocation()
    {
        ArmyView army = ArmyView;
        if (army is not null && army.Location.X != -1)
        {
            CenterViewTo(army.Location.X, army.Location.Y, mapLevel: army.Location.MapLevel);
        }
    }

    // Army.PAS:284
    public void SetArmyView(ArmyView armyView) => ArmyView.Assign(armyView, engine: GetEngine());

}
