// Translated from AoWE.pas.
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.AI.Groups;
using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;

namespace Aow.Game.AI;

// player, actions, action, action index, cycles, move executer, phase, progress
public sealed partial class AIPlayerControl : EngineObject, IMapRelease
{
    // AI.pas:84
    public AIPlayerControl(CustomNode? owner) : base(owner)
    {
        Actions = new AIPlayerActionList(null) { Holder = CreationHolder() };
        MoveExecutor = new AIMoveExecutor(null) { Holder = CreationHolder() };
        _processCyclesMax = 10;
    }

    // The player sets itself in the initializer.
    public Player Player { get; init; } = null!;
    // The constructor makes it. Only a disposed control has none, and a reader that asks for that state reads the
    // nullable twin.
    [AllowNull]
    public AIPlayerActionList Actions { get => field!; private set; }
    public AIPlayerActionList? ActionsOrNull => Actions;

    private AIPlayerAction? _action;
    private int _actionIndex;
    private int _processCyclesMax;

    // The constructor makes it. Only a disposed control has none, and a reader that asks for that state reads the
    // nullable twin.
    [AllowNull]
    public AIMoveExecutor MoveExecutor { get => field!; private set; }
    public AIMoveExecutor? MoveExecutorOrNull => MoveExecutor;
    public AIPlayerProcessPhase Phase { get; private set; }

    public float DefenseStrengthMultiplier { get; set; }

    // AI.pas:92
    public override void Dispose()
    {
        try
        {
            Reset();
        }
        catch (Exception error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
        }

        try
        {
            ActionsOrNull?.Dispose();
        }
        catch (Exception error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
        }

        Actions = null;
        try
        {
            MoveExecutorOrNull?.Dispose();
        }
        catch (Exception error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
        }

        MoveExecutor = null;
        base.Dispose();
    }

    // AI.pas:108
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        DefenseStrengthMultiplier = persister.Single("DefenseStrengthMultiplier", value: DefenseStrengthMultiplier);
    }

    // AI.pas:114
    public void ReleaseMapAfterChildren() => Deactivate();

    // AI.pas:120
    public int ListAvailableTransporters(UnitList units)
    {
        int result = 0;
        Player player = Player;
        for (int i = 0, last = player.Armies.Count - 1; i <= last; i++)
        {
            Troop? troop = player.Armies.GetArmy(i).Transporter(255);
            if (troop is not null)
            {
                AIGroup? group = troop.Group;
                if (group is null || group.EngineClass.ClassId == TransportAIGroup.ClassId)
                {
                    _ = units.AddUnit(troop);
                    result += 1;
                }
            }
        }

        return result;
    }

    // AI.pas:143
    public int UnitIndexToPriority(int unitIndex) => RosterTables.GetUnitIndexAIPriority(unitIndex, player: Player.PlayerIndex, relation: 0, engine: GetEngine());

    // AI.pas:148
    public void Reset()
    {
        Phase = AIPlayerProcessPhase.None;
        _actionIndex = -1;
        DeactivateAction();
        Actions.Clear();
    }

    // AI.pas:156
    public void SetupProcessPhase(AIPlayerProcessPhase phase)
    {
        Actions.Clear();
        for (int i = 0, last = GetEngine().StrategicMap.AIPlayerActionManager.GetCount() - 1; i <= last; i++)
        {
            AIPlayerActionClass actionClass = GetEngine().StrategicMap.AIPlayerActionManager.GetRegisteredClasses(i);
            if (actionClass.SupportedPhases.Contains(phase.ToFlag()))
            {
                AIPlayerAction action = actionClass.CreateInstance(null, holder: CreationHolder());
                if (action.Setup(this, phase))
                {
                    action.SetOwner(Actions);
                }
                else
                {
                    action.Dispose();
                }
            }
        }

        Phase = phase;
    }

    // AI.pas:176
    public int GetProcessCyclesMax() => !Player.SingleProcessCycle ? _processCyclesMax : 1;

    // AI.pas:182
    public void Activate(AIExecutor executor)
    {
        Reset();
        StrategicMap strategicMap = GetEngine().StrategicMap;
        DefenseStrengthMultiplier = strategicMap.Day < 10 ? (float)(strategicMap.Day * 0.1) : 1;

        SetupProcessPhase(AIPlayerProcessPhase.Main);
        switch (Player.PlayerType)
        {
            case PlayerType.Cpu1:
                _processCyclesMax = 5;
                break;
            case PlayerType.Cpu2:
                _processCyclesMax = 7;
                break;
            case PlayerType.Cpu3:
                _processCyclesMax = 9;
                break;
            case PlayerType.Cpu4:
                _processCyclesMax = 9;
                break;
            case PlayerType.Cpu5:
                _processCyclesMax = 9;
                break;
            case PlayerType.Independent:
                _processCyclesMax = 3;
                break;
            case PlayerType.Human:
            case PlayerType.Free:
            default:
                break;
        }
    }

    // AI.pas:198
    public void Deactivate() => Reset();

    // AI.pas:203
    public GroupBehavior GetRandomGroupBehavior()
    {
        Player player = Player;
        if (Player.PlayerIndex == PlayerId.Independent)
        {
            int random = GetEngine().StrategicMap.PortRandom(10);
            StrategicMapIndependentAIMode independentAIMode = GetEngine().StrategicMap.IndependentAIMode;
            return s_independentGroupBehaviorTable[(int)independentAIMode][random];
        }
        else
        {
            int random = GetEngine().StrategicMap.PortRandom(10);
            return s_player2GroupBehaviorTable[(int)player.Behavior][random];
        }
    }

    private readonly record struct PlayerPriority(int PlayerIndex, int Priority);

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    private readonly record struct SkirmishCandidate(Troop Troop, int Priority)
    {
        public bool Equals(SkirmishCandidate other)
            => throw new NotSupportedException("SkirmishCandidate does not support value equality or identity hashing (issue 417).");

        public override int GetHashCode()
            => throw new NotSupportedException("SkirmishCandidate does not support identity hashing on the game thread (issue 417).");
    }

    // AI.pas:213
    public void UpdateSkirmishGroups()
    {
        // GetGroups(i) is the enumerated group. EngineClass caches on every group, as the loop did.
        int skirmishCount = Player.AIGroups.Count(static group => group.EngineClass.ClassId == SkirmishAIGroup.ClassId);

        int wantedCount;
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.Day > 5)
        {
            wantedCount = Player.AIGroups.Count / 6;
            if (wantedCount > 4)
            {
                wantedCount = 4;
            }

            if (wantedCount == 0 && (strategicMap.Day & 0b0001_0000) == 0b0001_0000)
            {
                wantedCount = 1;
            }
        }
        else
        {
            wantedCount = 2;
        }

        if (skirmishCount < wantedCount)
        {
            List<SkirmishCandidate> units = [];
            AIGroup? group;
            for (int i = Player.AIGroups.Count - 1; i >= 0; i--)
            {
                group = Player.AIGroups.GetGroups(i);
                if (group.TargetType != AIGroupTargetStatus.Execute && group.EngineClass.ClassId != FortifyAIGroup.ClassId && group.EngineClass.ClassId != SkirmishAIGroup.ClassId && group.EngineClass.ClassId != GuardAreaAIGroup.ClassId && group.EngineClass.ClassId != GuardAIGroup.ClassId && group.EngineClass.ClassId != TransportAIGroup.ClassId)
                {
                    int groupPriority = group.GetProcessPriority() * -10;
                    for (int j = group.Units.Count - 1; j >= 0; j--)
                    {
                        Troop? troop = group.Units.GetUnit(j);
                        if (troop is not Hero)
                        {
                            int unitPriority = troop.Moves;
                            if (troop.GetMoveTypes().Contains(MoveTypes.Flying))
                            {
                                unitPriority += 15;
                            }

                            units.Add(new SkirmishCandidate(troop, Priority: unitPriority + groupPriority));
                        }
                    }
                }
            }

            units.SortDelphiDescending(key: candidate => candidate.Priority);
            while (skirmishCount < wantedCount && units.Count != 0)
            {
                group = GetEngine().StrategicMap.AIGroupManager.CreateGroup(Player.PlayerIndex, relation: 0, behavior: GroupBehavior.Skirmish);
                RefCountedInitialization.HandOffAndRelease(group, handOff: () =>
                {
                    SkirmishCandidate bestCandidate = units[0];
                    _ = group.AddUnit(bestCandidate.Troop);
                });
                skirmishCount += 1;
                units.RemoveAt(0);
            }
        }
    }

    // AI.pas:270
    // A throw in Activate leaves no current action. The cycle catches it in ActivateActionInCycle
    // (deviations.md section 27).
    public bool ActivateAction(int index)
    {
        DeactivateAction();
        _action = Actions.GetActions(index);
        bool result = false;
        try
        {
            result = _action.Activate();
        }
        finally
        {
            if (!result)
            {
                _action = null;
            }
        }

        return result;
    }

    // AI.pas:278
    // A throw in Deactivate still clears the current action (deviations.md section 27).
    public void DeactivateAction()
    {
        AIPlayerAction? action = _action;
        if (action is not null)
        {
            try
            {
                action.Deactivate();
            }
            finally
            {
                _action = null;
            }
        }
    }

    // AI.pas:290
    // The original checks player status. Unknown is not cleared before appending.
    public void ListPeaceWarUnknownPlayers(List<byte> peace, List<byte> war, List<byte> unknown)
    {
        peace.Clear();
        war.Clear();
        peace.Add(PlayerIdExtensions.ToOriginal(Player.PlayerIndex).TruncateToByte());
        StrategicMap strategicMap = GetEngine().StrategicMap;
        for (int playerNumber = 1, last = strategicMap.Players.Count - 1; playerNumber <= last; playerNumber++)
        {
            if (playerNumber != PlayerIdExtensions.ToOriginal(Player.PlayerIndex))
            {
                if (strategicMap.Players.GetPlayers(playerNumber).Status == PlayerStatus.Playing)
                {
                    DiplomaticRelation relation = strategicMap.Players.GetDiplomaticRelation(Player.PlayerIndex, otherPlayer: PlayerId.FromOriginal((sbyte)playerNumber));
                    if (relation is DiplomaticRelation.Peace or DiplomaticRelation.Alliance)
                    {
                        peace.Add(playerNumber.TruncateToByte());
                    }
                    else
                    {
                        if (relation == DiplomaticRelation.War)
                        {
                            war.Add(playerNumber.TruncateToByte());
                        }
                        else
                        {
                            if (relation == DiplomaticRelation.Unknown)
                            {
                                if (Player.GetFirstDaySeen(PlayerId.FromOriginal((sbyte)playerNumber)) != -1)
                                {
                                    unknown.Add(playerNumber.TruncateToByte());
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    // AI.pas:311
    public void ListIdealPeaceWarPlayers(List<byte> peace, List<byte> war)
    {
        peace.Clear();
        war.Clear();
        List<PlayerPriority> priorities = [];
        priorities.Add(new PlayerPriority(PlayerIdExtensions.ToOriginal(Player.PlayerIndex), Priority: 999));
        for (int playerNumber = 1, last = GetEngine().StrategicMap.Players.Count - 1; playerNumber <= last; playerNumber++)
        {
            if (playerNumber != PlayerIdExtensions.ToOriginal(Player.PlayerIndex) && GetEngine().StrategicMap.Players.GetPlayers(playerNumber).Status == PlayerStatus.Playing)
            {
                int priority = 0;
                StrategicMap strategicMap = GetEngine().StrategicMap;
                DiplomaticRelation relation = strategicMap.Players.GetDiplomaticRelation(Player.PlayerIndex, otherPlayer: PlayerId.FromOriginal((sbyte)playerNumber));
                Player? otherPlayer = strategicMap.Players.GetPlayers(playerNumber);
                Player? ownPlayer = strategicMap.Players.GetPlayers(Player.PlayerIndex);
                Status raceRelation = strategicMap.Races.GetRace(ownPlayer.PlayerRace).GetDefaultRaceRelation(otherPlayer.PlayerRace);
                DiplomaticAction? action = Player.DiplomaticActions.FindLastAction(DeclareWar.Kind, reaction: DiplomaticActionReaction.None, source: PlayerId.FromOriginal(playerNumber.TruncateToSByte()), target: Player.PlayerIndex, otherPlayerNumber: -1);
                if (action is not null)
                {
                    int days = GetEngine().StrategicMap.Day - action.Day;
                    if (days < 30)
                    {
                        priority = days + (priority - 30);
                    }
                }

                switch (raceRelation)
                {
                    case Status.Hostile:
                    case Status.Wary:
                        priority += 0;
                        break;
                    case Status.Neutral:
                        priority += 10;
                        break;
                    case Status.Polite:
                    case Status.Friendly:
                        priority += 20;
                        break;
                    default:
                        break;
                }

                if (relation == DiplomaticRelation.Alliance)
                {
                    priority += 50;
                }
                else
                {
                    if (relation == DiplomaticRelation.Peace)
                    {
                        priority += 15;
                    }
                }

                if (GetEngine().StrategicMap.Players.GetPlayers(playerNumber).PlayerType == PlayerType.Human && Player.PlayerType is PlayerType.Cpu3 or PlayerType.Cpu4 or PlayerType.Cpu5)
                {
                    priority -= 5;
                }

                priorities.Add(new PlayerPriority(playerNumber, Priority: priority));
            }
        }

        priorities.SortDelphiDescending(key: playerPriority => playerPriority.Priority);
        PlayerPriority middlePriority;
        // The first half, in stored order. Add appends into the byte list.
        foreach (PlayerPriority playerPriority in priorities.Take(priorities.Count / 2))
        {
            peace.Add(playerPriority.PlayerIndex.TruncateToByte());
        }

        // The second half from the end, so the higher index is added first.
        foreach (PlayerPriority playerPriority in Enumerable.Reverse(priorities).Take(priorities.Count / 2))
        {
            war.Add(playerPriority.PlayerIndex.TruncateToByte());
        }

        if ((priorities.Count & 1) != 0)
        {
            middlePriority = priorities[priorities.Count / 2];
            int middlePlayerNumber = middlePriority.PlayerIndex;
            // { The middle player relation is evaluated directly below. }
            StrategicMap engineStrategicMap = GetEngine().StrategicMap;
            Player? otherPlayer = engineStrategicMap.Players.GetPlayers(middlePlayerNumber);
            Player? ownPlayer = engineStrategicMap.Players.GetPlayers(Player.PlayerIndex);
            Status defaultRaceRelation = engineStrategicMap.Races.GetRace(ownPlayer.PlayerRace).GetDefaultRaceRelation(otherPlayer.PlayerRace);
            (defaultRaceRelation is Status.Hostile or Status.Wary ? war : peace).Add(middlePlayerNumber.TruncateToByte());
        }
    }

    // AI.pas:375
    public bool CanOfferPeace(PlayerId? player)
    {
        bool result;
        if (!(Player.DiplomaticRelations.GetHistory(player).GetRelationOnDay(0) == DiplomaticRelation.War && Player.DiplomaticRelations.GetDiplomaticRelation(player) == DiplomaticRelation.War))
        {
            List<byte> idealPeace = [];
            List<byte> idealWar = [];
            List<byte> peace = [];
            List<byte> war = [];
            List<byte> unknown = [];
            ListPeaceWarUnknownPlayers(peace, war, unknown);
            ListIdealPeaceWarPlayers(idealPeace, war: idealWar);
            _ = war.Remove((byte)PlayerIdExtensions.ToOriginal(player));
            _ = unknown.Remove((byte)PlayerIdExtensions.ToOriginal(player));
            _ = peace.Remove((byte)PlayerIdExtensions.ToOriginal(player));
            int peaceCount = peace.Count;
            int warCount = war.Count;
            int peaceIndex = idealPeace.IndexOf((byte)PlayerIdExtensions.ToOriginal(player));
            int warIndex = idealWar.IndexOf((byte)PlayerIdExtensions.ToOriginal(player));
            for (int i = 0, last = unknown.Count - 1; i <= last; i++)
            {
                int index = idealPeace.IndexOf(unknown[i]);
                if (index != -1)
                {
                    if (peaceIndex == -1 || index < peaceIndex)
                    {
                        peaceCount += 1;
                    }
                    else
                    {
                        warCount += 1;
                    }
                }

                index = idealWar.IndexOf(unknown[i]);
                if (index != -1)
                {
                    if (warIndex == -1 || index < warIndex)
                    {
                        warCount += 1;
                    }
                    else
                    {
                        peaceCount += 1;
                    }
                }
            }

            result = !(peaceCount > warCount && !(warCount == 0 && peaceCount == 1 && GetEngine().StrategicMap.Players.ActivePlayers.Count > 2));
            if (Player.PlayerType is PlayerType.Cpu3 or PlayerType.Cpu4 or PlayerType.Cpu5)
            {
                StrategicMap strategicMap = GetEngine().StrategicMap;
                Player? otherPlayer = strategicMap.Players.GetPlayers((sbyte)PlayerIdExtensions.ToOriginal(player));
                Player? ownPlayer = strategicMap.Players.GetPlayers(Player.PlayerIndex);
                Status defaultRaceRelation = strategicMap.Races.GetRace(ownPlayer.PlayerRace).GetDefaultRaceRelation(otherPlayer.PlayerRace);
                if (defaultRaceRelation is Status.Hostile or Status.Wary)
                {
                    result = false;
                }
            }
        }
        else
        {
            return false;
        }

        return result;
    }

    // AI.pas:426
    public bool CanDeclareWar(PlayerId? player)
    {
        bool result;
        if (!(Player.DiplomaticRelations.GetHistory(player).GetRelationOnDay(0) == DiplomaticRelation.Peace && Player.DiplomaticRelations.GetDiplomaticRelation(player) == DiplomaticRelation.Peace))
        {
            List<byte> idealPeace = [];
            List<byte> idealWar = [];
            List<byte> peace = [];
            List<byte> war = [];
            List<byte> unknown = [];
            ListPeaceWarUnknownPlayers(peace, war, unknown);
            ListIdealPeaceWarPlayers(idealPeace, war: idealWar);
            _ = peace.Remove((byte)PlayerIdExtensions.ToOriginal(player));
            _ = unknown.Remove((byte)PlayerIdExtensions.ToOriginal(player));
            _ = war.Remove((byte)PlayerIdExtensions.ToOriginal(player));
            int peaceCount = peace.Count;
            int warCount = war.Count;
            int peaceIndex = idealPeace.IndexOf((byte)PlayerIdExtensions.ToOriginal(player));
            int warIndex = idealWar.IndexOf((byte)PlayerIdExtensions.ToOriginal(player));
            for (int i = 0, last = unknown.Count - 1; i <= last; i++)
            {
                int index = idealPeace.IndexOf(unknown[i]);
                if (index != -1)
                {
                    if (peaceIndex == -1 || index < peaceIndex)
                    {
                        peaceCount += 1;
                    }
                    else
                    {
                        warCount += 1;
                    }
                }

                index = idealWar.IndexOf(unknown[i]);
                if (index != -1)
                {
                    if (warIndex == -1 || index < warIndex)
                    {
                        warCount += 1;
                    }
                    else
                    {
                        peaceCount += 1;
                    }
                }
            }

            result = !(warCount > peaceCount && Player.DiplomaticRelations.GetHistory(player).GetRelationOnDay(0) != DiplomaticRelation.War);
        }
        else
        {
            return false;
        }

        return result;
    }

    // AI.pas:472
    public bool CanProposeAlliance(PlayerId? player)
    {
        bool result;
        if (CanOfferPeace(player) && Player.DiplomaticRelations.GetDiplomaticRelation(player) == DiplomaticRelation.Peace)
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            result = strategicMap.Day > 10;
            int lastModifiedOnDay = Player.DiplomaticRelations.GetHistory(player).LastModifiedOnDay;
            if (strategicMap.Day - lastModifiedOnDay < 8)
            {
                result = false;
            }

            Player? otherPlayer = strategicMap.Players.GetPlayers((sbyte)PlayerIdExtensions.ToOriginal(player));
            Player? ownPlayer = strategicMap.Players.GetPlayers(Player.PlayerIndex);
            Status defaultRaceRelation = strategicMap.Races.GetRace(ownPlayer.PlayerRace).GetDefaultRaceRelation(otherPlayer.PlayerRace);
            if (defaultRaceRelation is Status.Hostile or Status.Wary)
            {
                return false;
            }
        }
        else
        {
            return false;
        }

        return result;
    }

    private static readonly ImmutableArray<ImmutableArray<GroupBehavior>> s_player2GroupBehaviorTable = [[GroupBehavior.Normal, GroupBehavior.Normal, GroupBehavior.Normal, GroupBehavior.Normal, GroupBehavior.Normal, GroupBehavior.Normal, GroupBehavior.Normal, GroupBehavior.Normal, GroupBehavior.Normal, GroupBehavior.Normal], [GroupBehavior.Aggressive, GroupBehavior.Aggressive, GroupBehavior.Aggressive, GroupBehavior.Aggressive, GroupBehavior.Aggressive, GroupBehavior.Aggressive, GroupBehavior.Aggressive, GroupBehavior.Aggressive, GroupBehavior.Aggressive, GroupBehavior.Aggressive], [GroupBehavior.Defensive, GroupBehavior.Defensive, GroupBehavior.Defensive, GroupBehavior.Defensive, GroupBehavior.Defensive, GroupBehavior.Defensive, GroupBehavior.Defensive, GroupBehavior.Defensive, GroupBehavior.Defensive, GroupBehavior.Defensive], [GroupBehavior.Expand, GroupBehavior.Expand, GroupBehavior.Expand, GroupBehavior.Expand, GroupBehavior.Expand, GroupBehavior.Expand, GroupBehavior.Expand, GroupBehavior.Expand, GroupBehavior.Expand, GroupBehavior.Expand], [GroupBehavior.Scorch, GroupBehavior.Scorch, GroupBehavior.Scorch, GroupBehavior.Scorch, GroupBehavior.Scorch, GroupBehavior.Scorch, GroupBehavior.Scorch, GroupBehavior.Scorch, GroupBehavior.Scorch, GroupBehavior.Scorch]];
    private static readonly ImmutableArray<ImmutableArray<GroupBehavior>> s_independentGroupBehaviorTable = [[GroupBehavior.Passive, GroupBehavior.Passive, GroupBehavior.Passive, GroupBehavior.Passive, GroupBehavior.Passive, GroupBehavior.Passive, GroupBehavior.Passive, GroupBehavior.Passive, GroupBehavior.Passive, GroupBehavior.Passive], [GroupBehavior.Patrol, GroupBehavior.Scout, GroupBehavior.Passive, GroupBehavior.Passive, GroupBehavior.Passive, GroupBehavior.Passive, GroupBehavior.Passive, GroupBehavior.Passive, GroupBehavior.Passive, GroupBehavior.Passive], [GroupBehavior.Patrol, GroupBehavior.Patrol, GroupBehavior.Scout, GroupBehavior.Scout, GroupBehavior.Passive, GroupBehavior.Passive, GroupBehavior.Passive, GroupBehavior.Passive, GroupBehavior.Passive, GroupBehavior.Passive], [GroupBehavior.Patrol, GroupBehavior.Patrol, GroupBehavior.Scout, GroupBehavior.Scout, GroupBehavior.Suicidal, GroupBehavior.Suicidal, GroupBehavior.Raid, GroupBehavior.Passive, GroupBehavior.Passive, GroupBehavior.Passive]];
}
