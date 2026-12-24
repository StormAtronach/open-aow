// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Combat;

using Aow.Game.Magic.Abilities;

using Aow.Game.Session;

using Aow.Game.Units;

using Aow.Rtl;

namespace Aow.Game.Events;

// ArmyView. ArmyText. ArmyMessages. ArmyIcon. DamageValues. DamageTypes. GameOver
public partial class ArmyEventLog : EventLog
{
    // Army.PAS:141
    public ArmyEventLog(CustomNode? owner, EngineObject holder) : base(owner, holder: holder)
    {
        try
        {
            ArmyMessages = new DelphiStringList();
            ArmyView = new ArmyView(null) { Holder = CreationHolder() };
            DamageValues = [];
            DamageTypes = [];
        }
        catch
        {
            RefCountedInitialization.ReleaseOnFailure(this);
            throw;
        }
    }

    public new const int ClassId = 131_608;

    public ArmyView ArmyView { get; }

    public string ArmyText { get; set; } = "";

    public DelphiStringCollection ArmyMessages { get; }

    public int ArmyIcon { get; set; }

    /// <summary>The damage of each unit of <see cref="ArmyView"/>, by unit index. A log with no damage holds none.</summary>
    public List<byte> DamageValues { get; }

    /// <summary>
    /// The stored default of <see cref="DamageValues"/>, 0 from the constructor. A read past the
    /// end returns it.
    /// </summary>
    public byte DamageValuesDefault { get; private set; }

    public List<byte> DamageTypes { get; }

    /// <summary>
    /// The stored default of <see cref="DamageTypes"/>, 0 from the constructor. A read past the end
    /// returns it.
    /// </summary>
    public byte DamageTypesDefault { get; private set; }

    private bool _gameOver;

    // Army.PAS:150
    public override void Dispose()
    {
        // A log whose constructor threw is released half built, so this test is live.
        ArmyView?.Dispose();
        base.Dispose();
    }

    // Army.PAS:162
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        persister.Object("ArmyView", objectValue: ArmyView);
        ArmyText = persister.String("ArmyText", value: ArmyText);
        persister.Lines(name: "ArmyMessages", lines: ArmyMessages);
        ArmyIcon = persister.Int32("ArmyIcon", value: ArmyIcon);
        DamageValuesDefault = persister.ByteList(name: "DamageValues", list: DamageValues, defaultValue: DamageValuesDefault);
        DamageTypesDefault = persister.ByteList(name: "DamageTypes", list: DamageTypes, defaultValue: DamageTypesDefault);
        _gameOver = persister.Boolean("GameOver", value: _gameOver);
    }

    // Army.PAS:184
    public override string GetText() => ArmyText;

    // Army.PAS:174
    public override int LeftIcon => PlayerIdExtensions.ToOriginal(ArmyView.Player) > 0 ? GetEngine().StrategicMap.Players.GetPlayers(ArmyView.Player).PlayerRace : 12;

    // Army.PAS:218
    public override bool Execute(bool immediate, ExecuteTrigger trigger, ExecuteDoneEvent? done)
    {
        switch (trigger)
        {
            case ExecuteTrigger.User:
                GetEngine().StrategicMap.TriggerExecuteEventLog(this, immediate: false, done);
                return true;
            case ExecuteTrigger.Event:
            case ExecuteTrigger.NewTurn:
                bool showEvent = false;
                if (GetEngine().StrategicMap.SeatedPlayer == Player || GetEngine().StrategicMap.SeatedPlayer == ArmyView.Player)
                {
                    showEvent = showEvent || (GetEngine().StrategicMap.PlayMode == PlayMode.Turn && GetEngine().Registry.GetClassicWindowPopupEvents().Contains(WindowPopupEvents.PartyDamage));
                    showEvent = showEvent || (GetEngine().StrategicMap.PlayMode == PlayMode.Simultaneous && GetEngine().Registry.GetSimultaneousWindowPopupEvents().Contains(WindowPopupEvents.PartyDamage));
                }

                showEvent = showEvent || _gameOver;
                if (showEvent)
                {
                    GetEngine().StrategicMap.TriggerExecuteEventLog(this, immediate: false, done);
                    return true;
                }

                break;
            default:
                break;
        }

        return false;
    }

    // Army.PAS:248
    public override void ViewLocation()
    {
        ArmyView army = ArmyView;
        if (army is not null && army.Location.X != -1)
        {
            CenterViewTo(army.Location.X, army.Location.Y, mapLevel: army.Location.MapLevel);
        }
    }

    // Army.PAS:181
    public void SetArmyView(ArmyView armyView) => ArmyView.Assign(armyView, engine: GetEngine());

    // Army.PAS:187
    public bool LeaderKilled()
    {
        bool result = false;
        int index = ArmyView.Units.Count;
        while (!result && index != 0)
        {
            index -= 1;
            // A log with fewer damage values than units (the tornado log stores none) reads the stored default, as TByteList.Get does.
            result = ArmyView.Units.GetUnit(index) is Leader && ArmyView.Units.GetUnit(index).GetHitPoints() <= DamageValues.ItemOrDefault(index, defaultValue: DamageValuesDefault);
        }

        return result;
    }

    // Army.PAS:200
    public bool PartyDestroyed()
    {
        bool result = true;
        int index = ArmyView.Units.Count;
        while (result && index != 0)
        {
            index -= 1;
            // A log with fewer damage values than units (the tornado log stores none) reads the stored default, as TByteList.Get does.
            result = result && ArmyView.Units.GetUnit(index).GetHitPoints() <= DamageValues.ItemOrDefault(index, defaultValue: DamageValuesDefault);
        }

        return result;
    }

    // Army.PAS:212
    public void ValidateGameOver() => _gameOver = LeaderKilled() || (PartyDestroyed() && GetEngine().StrategicMap.Players.GetPlayers(ArmyView.Player).Armies.GetCount() == 1);

}
