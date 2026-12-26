// Translated from AoWE.pas.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Audio;

using Aow.Game.Session;

using Aow.Game.World.Map;
using Aow.Graphics;

namespace Aow.Game.Events;

// Action
public partial class DiplomaticActionEventLog(CustomNode? owner, EngineObject holder) : EventLog(owner, holder: holder)
{

    // Diplomacy.pas:1199
    public new const int ClassId = 131_347;

    // SetDiplomaticAction files it when the log is created, and a stored log loads its own. Before that and
    // after Dispose it is null, and a reader that asks for that state reads the nullable twin.
    [AllowNull]
    public DiplomaticAction Action { get; set; }
    public DiplomaticAction? ActionOrNull => Action;

    // Diplomacy.pas:1170
    public override void Dispose()
    {
        DiplomaticAction? action = ActionOrNull;
        if (action is not null)
        {
            _ = action.Release();
            Action = null;
        }

        base.Dispose();
    }

    // Diplomacy.pas:1202
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        Action = persister.Created("Action", objectValue: Action);
    }

    // Diplomacy.pas:1182
    protected internal override void ForEachForward(EngineNotice notice, Action<EngineObject> visit, Action runAfterChildren)
    {
        base.ForEachForward(notice, visit: visit, runAfterChildren: runAfterChildren);
        visit(Action);
    }

    // Diplomacy.pas:1265
    public override string GetText() => Action.Proposal.LogText(Action);

    // Diplomacy.pas:1228
    public override Color GetTextColor()
    {
        int raceIndex;
        if (Action.Proposal.SignedAsOtherPlayer)
        {
            bool isPlayerValid = PlayerIdExtensions.ToOriginal(Action.OtherPlayer) > 0;
            if (isPlayerValid)
            {
                int count = GetEngine().StrategicMap.Players.Count;
                isPlayerValid = PlayerIdExtensions.ToOriginal(Action.OtherPlayer) < count;
            }

            raceIndex = isPlayerValid ? GetEngine().StrategicMap.Players.GetPlayers(Action.OtherPlayer).PlayerRace : 12;

            return RaceColors[raceIndex];
        }
        else
        {
            if (Action.Reaction == DiplomaticActionReaction.Accept)
            {
                bool isPlayerValid = PlayerIdExtensions.ToOriginal(Action.Target) > 0;
                if (isPlayerValid)
                {
                    int count = GetEngine().StrategicMap.Players.Count;
                    isPlayerValid = PlayerIdExtensions.ToOriginal(Action.Target) < count;
                }

                raceIndex = isPlayerValid ? GetEngine().StrategicMap.Players.GetPlayers(Action.Target).PlayerRace : 12;

                return RaceColors[raceIndex];
            }
            else
            {
                StrategicMap strategicMap = GetEngine().StrategicMap;
                if (strategicMap.SeatedPlayer != Action.Source)
                {
                    bool isPlayerValid = PlayerIdExtensions.ToOriginal(Action.Source) > 0;
                    if (isPlayerValid)
                    {
                        int count = strategicMap.Players.Count;
                        isPlayerValid = PlayerIdExtensions.ToOriginal(Action.Source) < count;
                    }

                    raceIndex = isPlayerValid ? strategicMap.Players.GetPlayers(Action.Source).PlayerRace : 12;

                    return RaceColors[raceIndex];
                }
                else
                {
                    bool isPlayerValid = PlayerIdExtensions.ToOriginal(Action.Target) > 0;
                    if (isPlayerValid)
                    {
                        int count = strategicMap.Players.Count;
                        isPlayerValid = PlayerIdExtensions.ToOriginal(Action.Target) < count;
                    }

                    raceIndex = isPlayerValid ? strategicMap.Players.GetPlayers(Action.Target).PlayerRace : 12;

                    return RaceColors[raceIndex];
                }
            }
        }
    }

    // Diplomacy.pas:1333
    public override int LeftIcon
    {
        get
        {
            DiplomaticAction action = Action;
            if (!action.Proposal.SignedAsOtherPlayer)
            {
                bool isPlayerValid = PlayerIdExtensions.ToOriginal(action.Source) > 0;
                if (isPlayerValid)
                {
                    int count = GetEngine().StrategicMap.Players.Count;
                    isPlayerValid = PlayerIdExtensions.ToOriginal(action.Source) < count;
                }

                return isPlayerValid ? GetEngine().StrategicMap.Players.GetPlayers(action.Source).PlayerRace : -1;
            }
            else
            {
                bool isPlayerValid = PlayerIdExtensions.ToOriginal(action.OtherPlayer) > 0;
                if (isPlayerValid)
                {
                    int count = GetEngine().StrategicMap.Players.Count;
                    isPlayerValid = PlayerIdExtensions.ToOriginal(action.OtherPlayer) < count;
                }

                return isPlayerValid ? GetEngine().StrategicMap.Players.GetPlayers(action.OtherPlayer).PlayerRace : -1;
            }
        }
    }

    // Diplomacy.pas:1379
    public override int RightIcon
    {
        get
        {
            DiplomaticAction action = Action;
            bool isPlayerValid = PlayerIdExtensions.ToOriginal(action.Target) > 0;
            if (isPlayerValid)
            {
                int count = GetEngine().StrategicMap.Players.Count;
                isPlayerValid = PlayerIdExtensions.ToOriginal(action.Target) < count;
            }

            return isPlayerValid ? GetEngine().StrategicMap.Players.GetPlayers(action.Target).PlayerRace : -1;
        }
    }

    // Diplomacy.pas:1225
    public override bool Visible => true;

    // Diplomacy.pas:1208
    public override void PlayLoggedSfx(EventLogbook logbook) => AudioPlayback.PlaySample(Action.Proposal.LoggedSample);

    // Diplomacy.pas:1217
    public override void NotifyLogged(EventLogbook logbook)
    {
        base.NotifyLogged(logbook);
        DiplomaticAction? action = ActionOrNull;
        action?.EventLogId = Id;
    }

    // Diplomacy.pas:1414
    public override bool Execute(bool immediate, ExecuteTrigger trigger, ExecuteDoneEvent? done)
    {
        bool show = trigger == ExecuteTrigger.User;
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.SeatedPlayer == Action.Target || strategicMap.SeatedPlayer == Action.Source)
        {
            show = show || (strategicMap.PlayMode == PlayMode.Turn && GetEngine().Registry.GetClassicWindowPopupEvents().Contains(WindowPopupEvents.Diplomacy) && trigger == ExecuteTrigger.NewTurn);
            show = show || (strategicMap.PlayMode == PlayMode.Simultaneous && GetEngine().Registry.GetSimultaneousWindowPopupEvents().Contains(WindowPopupEvents.Diplomacy));
        }

        show = show && (trigger == ExecuteTrigger.User || Action.Reaction != DiplomaticActionReaction.Ignore);
        if (show)
        {
            strategicMap.TriggerExecuteEventLog(this, immediate: immediate, done);
            return true;
        }
        else
        {
            return false;
        }
    }

    // An answer to a player who left the game in the battle reaches nobody.
    public override bool IsDueAfterBattle(PlayerId? seat, bool hasFallen)
        => base.IsDueAfterBattle(seat, hasFallen) && Action.Reaction != DiplomaticActionReaction.Ignore
            && (Action.Reaction != DiplomaticActionReaction.None || Action.Proposal.View != ProposalView.Offer
                || GetEngine().StrategicMap.Players.GetPlayers(Action.Source).Status == PlayerStatus.Playing);

    // Diplomacy.pas:1188
    public void SetDiplomaticAction(DiplomaticAction? action)
    {
        DiplomaticAction? previousAction = ActionOrNull;
        if (previousAction != action)
        {
            _ = (previousAction?.Release());

            Action = action?.Copy<DiplomaticAction>(GetEngine());
        }
    }

    public override int MiddleIcon => Action.Proposal.MiddleIcon(Action);

    private static readonly ImmutableArray<Color> RaceColors = [new(48, 52, 224), new(255, 164, 102), new(44, 203, 175), new(135, 218, 254), new(65, 239, 96), new(253, 253, 21), new(228, 193, 165), new(253, 255, 247), new(188, 112, 179), new(233, 80, 80), new(187, 102, 66), new(152, 120, 121), new(168, 168, 168)];

    [SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "The Delphi P5DiplomaticExecute signature keeps data.")]
    internal static bool DiplomaticExecute(DiplomaticActionEventLog log, bool immediate, ExecuteTrigger trigger, object data, ExecuteDoneEvent done)
    {
        bool result = trigger == ExecuteTrigger.User;
        StrategicMap strategicMap = log.GetEngine().StrategicMap;
        if (log.Action.Target == strategicMap.SeatedPlayer || log.Action.Source == strategicMap.SeatedPlayer)
        {
            result = result || (strategicMap.PlayMode == PlayMode.Turn && log.GetEngine().Registry.GetClassicWindowPopupEvents().Contains(WindowPopupEvents.Diplomacy) && trigger == ExecuteTrigger.NewTurn);
            result = result || (strategicMap.PlayMode == PlayMode.Simultaneous && log.GetEngine().Registry.GetSimultaneousWindowPopupEvents().Contains(WindowPopupEvents.Diplomacy));
        }
        result = result && (trigger == ExecuteTrigger.User || log.Action.Reaction != DiplomaticActionReaction.Ignore);
        if (!result)
        {
            return false;
        }

        strategicMap.TriggerExecuteEventLog(log, immediate, done);
        return true;
    }
}
