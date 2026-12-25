// Translated from AoWE.pas.

using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Rtl;
using Aow.Rtl.Host;

namespace Aow.Game.Commands;

// combat mode, combat type, ignore defenders
public partial class ArmyCombatMoveTokenEvent(CustomNode? owner) : MoveArmyTokenEvent(owner)
{
    public new const int ClassId = 135_426;

    private ArmyCombatMoveTokenEventMode _combatMode;
    private CombatType _combatType;
    private bool _ignoreDefenders;

    // The hot-seat callback releases this lock. A second call finds it gone.
    private GameOverEventLock? _hotSeatGameOverLock;

    // MoveT.PAS:2513
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        _combatType = persister.Enum("CombatType", value: _combatType);
    }

    // MoveT.PAS:3085
    public override MoveStatus ProcessMove()
    {
        // { Retain Result assignment and place combat execution first. }
        MoveStatus result = MoveStatus.Moving;
        if (_combatMode == ArmyCombatMoveTokenEventMode.RestoringHotSeat)
        {
            return MoveStatus.Moving;
        }

        if (_combatMode == ArmyCombatMoveTokenEventMode.SetupHotSeat)
        {
            return MoveStatus.Moving;
        }
        else
        {
            if (_combatMode == ArmyCombatMoveTokenEventMode.CancelCombat)
            {
                return MoveStatus.Done;
            }
            else
            {
                if (_combatMode != ArmyCombatMoveTokenEventMode.RequestingCombatType)
                {
                    if (_combatMode != ArmyCombatMoveTokenEventMode.SetupReady)
                    {
                        result = base.ProcessMove();
                    }

                    if (_combatMode == ArmyCombatMoveTokenEventMode.SetupReady)
                    {
                        if (_combatType != CombatType.None)
                        {
                            ExecuteCombat();
                            return ArmyHexSpriteOrNull is null ? MoveStatus.Done : MoveStatus.Moving;
                        }
                        else
                        {
                            return MoveStatus.Done;
                        }
                    }
                }
            }
        }

        return result;
    }

    // MoveT.PAS:2519
    public override bool Validate() => base.Validate();

    // MoveT.PAS:2522
    public override void InitializeMove() => base.InitializeMove();

    // MoveT.PAS:3030
    public override bool Animating()
    {
        if (MoveIndex == 1 && _combatMode != ArmyCombatMoveTokenEventMode.CombatExecuted)
        {
            if (ArmyHexSprite.GetMoveStatus() != -1)
            {
                MapField field = GetMapField(Path[MoveIndex - 1].Location);
                return field.GetPlayer() is not null ? ArmyHexSprite.GetMoveStatus() < 50 : ArmyHexSprite.GetMoveStatus() < 100;
            }
            else
            {
                return false;
            }
        }
        else
        {
            return base.Animating();
        }
    }

    // MoveT.PAS:3046
    public override bool CanMoveNext()
    {
        if (MoveIndex == 1)
        {
            // { Evaluate the field without retaining a second reference. }
            sbyte defenderPlayerNumber = (sbyte)PlayerIdExtensions.ToOriginal(GetMapField(Path[0].Location).GetPlayer());
            if (PlayerIdExtensions.ToOriginal(ArmyHexSprite.Army.Player) != defenderPlayerNumber)
            {
                // A guard. ExecuteCombat takes the units of the army on the hex into the battle. On the start hex these
                // are the units that stay behind. No path attacks from the hex of an ally (deviations.md section 220).
                bool canFight = GateSwitches.EmulateOriginalBugs || defenderPlayerNumber == -1 || Path.Count == 2 || GetNoneMovingArmyHexSprite(GetMapField(Path[1].Location)) is not { } restingArmyHexSprite || CanJoin(restingArmyHexSprite);
                return canFight && GetEngine().StrategicMap.Players.GetPlayers(ArmyHexSprite.Army.Player).GameOverStatus == GameOverStatus.None;
            }
        }

        return base.CanMoveNext();
    }

    // MoveT.PAS:3061
    public override MoveStatus ExecuteMove()
    {
        if (MoveIndex == 1 && _combatMode == ArmyCombatMoveTokenEventMode.Moving)
        {
            MapField field = GetMapField(Path[0].Location);
            sbyte defenderPlayerNumber = (sbyte)PlayerIdExtensions.ToOriginal(field.GetPlayer());
            if (defenderPlayerNumber != -1 && defenderPlayerNumber != PlayerIdExtensions.ToOriginal(ArmyHexSprite.Army.Player) && !_ignoreDefenders)
            {
                int direction = GetDirection(MoveIndex + 1);
                if (direction == 0)
                {
                    direction = GetHexDirection(MoveIndex + 1);
                }

                if (direction is > 0 and <= 6)
                {
                    ArmyHexSprite.SetDirection(direction.TruncateToByte());
                }
                else
                {
                    ArmyHexSprite.SetDirection(0);
                }

                SetupCombat();
                return MoveStatus.Moving;
            }
            else
            {
                return base.ExecuteMove();
            }
        }
        else
        {
            return base.ExecuteMove();
        }
    }

    // MoveT.PAS:2504
    public override bool Setup(ArmyHexSprite armyHexSprite, int selection, MovePath path, ArmyMoveModes mode)
    {
        bool result = base.Setup(armyHexSprite, selection, path, mode);
        if (result && armyHexSprite.Army.Player == TargetPlayer)
        {
            result = false;
        }

        bool isFriendlyTarget = result && PlayerIdExtensions.ToOriginal(armyHexSprite.Army.Player) > 0 && PlayerIdExtensions.ToOriginal(TargetPlayer) > 0;
        if (isFriendlyTarget)
        {
            DiplomaticRelation diplomaticRelation = GetEngine().StrategicMap.Players.GetPlayers(armyHexSprite.Army.Player).DiplomaticRelations.GetDiplomaticRelation(TargetPlayer);
            isFriendlyTarget = diplomaticRelation is DiplomaticRelation.Peace or DiplomaticRelation.Alliance;
        }

        return !isFriendlyTarget && result;
    }

    // MoveT.PAS:2525
    public void RequestCombatTypeCallback(CombatTypeRequestEventLog request)
    {
        _combatType = request.CombatType;
        if (request.CreateNewMove)
        {
            CombatFlowControlTokenEvent flow;
            if (_combatType != CombatType.None)
            {
                // The initialize step below sets it.
                TokenControl flowControl = null!;
                // The initialize step below sets it.
                StrategicMap strategicMap = null!;
                flow = RefCountedInitialization.Run(
                    () => new CombatFlowControlTokenEvent(null),
                    initialize: built =>
                    {
                        strategicMap = GetEngine().StrategicMap;
                        built.Holder = CreationHolder();
                        built.Mode = CombatFlowControlModes.UnlockAIExecutor | CombatFlowControlModes.ActivateTacticalBattle | CombatFlowControlModes.EnableTurnTimer;
                        if (strategicMap.PlayMode == PlayMode.Simultaneous)
                        {
                            built.Mode |= CombatFlowControlModes.SetAutoSwitch;
                        }
                        built.Player = request.AttackerPlayer;
                        flowControl = strategicMap.TokenManager.GetTokenControl(strategicMap.SeatedPlayer);
                    });
                RefCountedInitialization.HandOffAndRelease(flow, handOff: () => flowControl.AddEvent(flow));
                ArmyHexSprite? armyHexSprite = ArmyHexSprite;
                int selection = Selection;
                // The request that starts a new move names its army.
                bool isStored = request.ArmyId!.RetrieveArmy(ref armyHexSprite, ref selection);
                ArmyHexSprite = armyHexSprite;
                Selection = selection;
                if (isStored)
                {
                    while (Path.Count > 2)
                    {
                        Path.Delete(2);
                    }

                    if (Path.Count == 2)
                    {
                        Path.List[1] = Path.List[1] with { MoveCost = 0 };
                    }

                    ArmyCombatMoveTokenEvent move = ArmyHexSprite.CreateArmyCombatMoveTokenEvent(ArmyHexSprite, selection: Selection, path: Path, mode: ArmyMoveModes.None);
                    if (move is not null)
                    {
                        RefCountedInitialization.HandOffAndRelease(move, handOff: () =>
                        {
                            // { created combat move }
                            move._combatType = request.CombatType;
                            StrategicMap engineStrategicMap = GetEngine().StrategicMap;
                            engineStrategicMap.TokenManager.GetTokenControl(engineStrategicMap.SeatedPlayer).AddEvent(move);
                        });
                    }
                    else
                    {
                        GetEngine().OutputDebugString("Cannot create CombatMoveTE");
                    }
                }
            }
            else
            {
                StrategicMap addEventStrategicMap = GetEngine().StrategicMap;
                if (addEventStrategicMap.PlayMode == PlayMode.Simultaneous)
                {
                    // The initialize step below sets it.
                    TokenControl flowControl = null!;
                    flow = RefCountedInitialization.Run(
                        () => new CombatFlowControlTokenEvent(null),
                        initialize: built =>
                        {
                            built.Holder = CreationHolder();
                            built.Mode = CombatFlowControlModes.SetAutoSwitch | CombatFlowControlModes.UnlockAIExecutor | CombatFlowControlModes.EnableTurnTimer;
                            flowControl = addEventStrategicMap.TokenManager.GetTokenControl(addEventStrategicMap.SeatedPlayer);
                        });
                    RefCountedInitialization.HandOffAndRelease(flow, handOff: () => flowControl.AddEvent(flow));
                }
            }
        }
        else
        {
            _combatMode = ArmyCombatMoveTokenEventMode.SetupReady;
        }
    }

    // MoveT.PAS:2568
    public void RestoreHotSeatMode()
    {
        GetEngine().StrategicMap.SetSeatedPlayer(null);
        StrategicMap strategicMap = GetEngine().StrategicMap;
        NewTurnEventLog log = RefCountedInitialization.Run(
            () => new NewTurnEventLog(null, holder: CreationHolder()),
            initialize: built =>
            {
                built.TurnPlayer = strategicMap.CurrentPlayer;
                built.Mode = NewTurnEventLogMode.Dialog;
                built.DialogStyle = NewTurnEventLogDialogStyles.None;
                if (strategicMap.CurrentPlayer == PlayerId.Independent)
                {
                    built.Text = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.IndependentsAreMovingText);
                }
                else
                {
                    StrategicMap engineStrategicMap = GetEngine().StrategicMap;
                    string name = engineStrategicMap.Players.GetPlayers(engineStrategicMap.CurrentPlayer).GetName();
                    built.Text = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.PlayerIsMovingFormat), arguments: [name]);
                }
            });
        RefCountedInitialization.HandOffAndRelease(log, handOff: () => GetEngine().StrategicMap.TriggerExecuteEventLog(log, immediate: true, done: null));
    }

    // MoveT.PAS:2584. A second call finds the holder gone, so it does not unlock again.
    public void RestoreHotSeatModeCallback(EventLog log)
    {
        GameOverEventLock? held = _hotSeatGameOverLock;
        if (held is null)
        {
            return;
        }

        _hotSeatGameOverLock = null;
        StrategicMap strategicMap = GetEngine().StrategicMap;
        strategicMap.SynchronizeBegin();
        try
        {
            RestoreHotSeatMode();
        }
        finally
        {
            // A throw from the restore still returns both locks and ends the synchronized section.
            try
            {
                strategicMap.AIExecutor.Unlock();
            }
            finally
            {
                try
                {
                    TeardownSequence.RunRelease(name: "hot seat game over", release: held.Dispose);
                }
                finally
                {
                    strategicMap.SynchronizeEnd();
                }
            }
        }

        _combatMode = ArmyCombatMoveTokenEventMode.Moving;
    }

    // MoveT.PAS:2594
    public void ShowHotSeatPlayerCallback(NewTurnEventLog log)
    {
        GetEngine().StrategicMap.SetSeatedPlayer(log.TurnPlayer);
        if (_combatMode == ArmyCombatMoveTokenEventMode.SetupHotSeat)
        {
            _combatMode = ArmyCombatMoveTokenEventMode.SetupReady;
        }
    }

    // MoveT.PAS:2600
    public void SetupCombat()
    {
        MapField field = GetMapField(Path[0].Location);
        if (_combatType == CombatType.None)
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            if (strategicMap.RequestCombatType && strategicMap.ConnectionType == PlayerConnectionType.Local)
            {
                if (GetEngine().Registry.GetCombatResolveMode() == GameSettings.CombatResolveMode.AlwaysFastBattle)
                {
                    _combatType = CombatType.Fast;
                    _combatMode = ArmyCombatMoveTokenEventMode.SetupReady;
                }
                else
                {
                    if (GetEngine().Registry.GetCombatResolveMode() == GameSettings.CombatResolveMode.AlwaysTacticalBattle)
                    {
                        bool isHumanInvolved = strategicMap.Players.GetPlayers(ArmyHexSprite.Army.Player).PlayerType == PlayerType.Human;
                        if (!isHumanInvolved)
                        {
                            bool isDefenderHuman = PlayerIdExtensions.ToOriginal(field.GetPlayer()) > 0;
                            if (isDefenderHuman)
                            {
                                sbyte defenderPlayerNumber = (sbyte)PlayerIdExtensions.ToOriginal(field.GetPlayer());
                                isDefenderHuman = GetEngine().StrategicMap.Players.GetPlayers(defenderPlayerNumber).PlayerType == PlayerType.Human;
                            }

                            isHumanInvolved = isDefenderHuman;
                        }

                        if (isHumanInvolved)
                        {
                            _combatType = CombatType.Tactical;
                            _combatMode = ArmyCombatMoveTokenEventMode.SetupReady;
                        }
                        else
                        {
                            _combatType = CombatType.Fast;
                            _combatMode = ArmyCombatMoveTokenEventMode.SetupReady;
                        }
                    }
                    else
                    {
                        // { Set the mode in both branches, as in the original. }
                        _combatMode = ArmyCombatMoveTokenEventMode.RequestingCombatType;
                    }
                }
            }
            else
            {
                StrategicMap engineStrategicMap = GetEngine().StrategicMap;
                if (engineStrategicMap.ConnectionType == PlayerConnectionType.Local && ((!engineStrategicMap.RequestCombatType && engineStrategicMap.Players.HumanPlayers.Count == 1) || (engineStrategicMap.RequestCombatType && engineStrategicMap.Players.GetPlayers(ArmyHexSprite.Army.Player).PlayerType == PlayerType.Human)))
                {
                    if (GetEngine().Registry.GetCombatResolveMode() == GameSettings.CombatResolveMode.AlwaysFastBattle)
                    {
                        _combatType = CombatType.Fast;
                        _combatMode = ArmyCombatMoveTokenEventMode.SetupReady;
                    }
                    else
                    {
                        if (GetEngine().Registry.GetCombatResolveMode() == GameSettings.CombatResolveMode.AlwaysTacticalBattle)
                        {
                            bool isHumanInvolved = engineStrategicMap.Players.GetPlayers(ArmyHexSprite.Army.Player).PlayerType == PlayerType.Human;
                            if (!isHumanInvolved)
                            {
                                bool isDefenderHuman = PlayerIdExtensions.ToOriginal(field.GetPlayer()) > 0;
                                if (isDefenderHuman)
                                {
                                    sbyte defenderPlayerNumber = (sbyte)PlayerIdExtensions.ToOriginal(field.GetPlayer());
                                    isDefenderHuman = GetEngine().StrategicMap.Players.GetPlayers(defenderPlayerNumber).PlayerType == PlayerType.Human;
                                }

                                isHumanInvolved = isDefenderHuman;
                            }

                            if (isHumanInvolved)
                            {
                                _combatType = CombatType.Tactical;
                                _combatMode = ArmyCombatMoveTokenEventMode.SetupReady;
                            }
                            else
                            {
                                _combatType = CombatType.Fast;
                                _combatMode = ArmyCombatMoveTokenEventMode.SetupReady;
                            }
                        }
                        else
                        {
                            // { Set the mode in both branches, as in the original. }
                            _combatMode = ArmyCombatMoveTokenEventMode.RequestingCombatType;
                        }
                    }
                }
                else
                {
                    StrategicMap getPlayersStrategicMap = GetEngine().StrategicMap;
                    bool isComputerDefending = getPlayersStrategicMap.ConnectionType == PlayerConnectionType.Email && getPlayersStrategicMap.Players.GetPlayers(ArmyHexSprite.Army.Player).PlayerType == PlayerType.Human && PlayerIdExtensions.ToOriginal(field.GetPlayer()) >= 0;
                    if (isComputerDefending)
                    {
                        sbyte defenderPlayerNumber = (sbyte)PlayerIdExtensions.ToOriginal(field.GetPlayer());
                        isComputerDefending = GetEngine().StrategicMap.Players.GetPlayers(defenderPlayerNumber).PlayerType != PlayerType.Human;
                    }

                    if (isComputerDefending)
                    {
                        if (GetEngine().Registry.GetCombatResolveMode() == GameSettings.CombatResolveMode.AlwaysFastBattle)
                        {
                            _combatType = CombatType.Fast;
                            _combatMode = ArmyCombatMoveTokenEventMode.SetupReady;
                        }
                        else
                        {
                            if (GetEngine().Registry.GetCombatResolveMode() == GameSettings.CombatResolveMode.AlwaysTacticalBattle)
                            {
                                bool isHumanInvolved = GetEngine().StrategicMap.Players.GetPlayers(ArmyHexSprite.Army.Player).PlayerType == PlayerType.Human;
                                if (!isHumanInvolved)
                                {
                                    bool isDefenderHuman = PlayerIdExtensions.ToOriginal(field.GetPlayer()) > 0;
                                    if (isDefenderHuman)
                                    {
                                        sbyte defenderPlayerNumber = (sbyte)PlayerIdExtensions.ToOriginal(field.GetPlayer());
                                        isDefenderHuman = GetEngine().StrategicMap.Players.GetPlayers(defenderPlayerNumber).PlayerType == PlayerType.Human;
                                    }

                                    isHumanInvolved = isDefenderHuman;
                                }

                                if (isHumanInvolved)
                                {
                                    _combatType = CombatType.Tactical;
                                    _combatMode = ArmyCombatMoveTokenEventMode.SetupReady;
                                }
                                else
                                {
                                    _combatType = CombatType.Fast;
                                    _combatMode = ArmyCombatMoveTokenEventMode.SetupReady;
                                }
                            }
                            else
                            {
                                // { Set the mode in both branches, as in the original. }
                                _combatMode = ArmyCombatMoveTokenEventMode.RequestingCombatType;
                            }
                        }
                    }
                    else
                    {
                        // { Original tests connection type here, not play mode. }
                        StrategicMap connectionTypeStrategicMap = GetEngine().StrategicMap;
                        if (connectionTypeStrategicMap.ConnectionType == PlayerConnectionType.Network)
                        {
                            bool isHumanInvolved = connectionTypeStrategicMap.Players.GetPlayers(ArmyHexSprite.Army.Player).PlayerType == PlayerType.Human;
                            if (!isHumanInvolved)
                            {
                                bool isDefenderHuman = PlayerIdExtensions.ToOriginal(field.GetPlayer()) > 0;
                                if (isDefenderHuman)
                                {
                                    sbyte defenderPlayerNumber = (sbyte)PlayerIdExtensions.ToOriginal(field.GetPlayer());
                                    isDefenderHuman = GetEngine().StrategicMap.Players.GetPlayers(defenderPlayerNumber).PlayerType == PlayerType.Human;
                                }

                                isHumanInvolved = isDefenderHuman;
                            }

                            if (isHumanInvolved)
                            {
                                StrategicMap victoryModeStrategicMap = GetEngine().StrategicMap;
                                switch (victoryModeStrategicMap.VictoryMode)
                                {
                                    case 0:
                                        _combatType = CombatType.Fast;
                                        _combatMode = ArmyCombatMoveTokenEventMode.SetupReady;
                                        break;
                                    case 2:
                                        _combatMode = ArmyCombatMoveTokenEventMode.RequestingCombatType;
                                        break;
                                    case 1:
                                        bool isDefenderHuman = victoryModeStrategicMap.Players.GetPlayers(ArmyHexSprite.Army.Player).PlayerType == PlayerType.Human && PlayerIdExtensions.ToOriginal(field.GetPlayer()) > 0;
                                        if (isDefenderHuman)
                                        {
                                            sbyte defenderPlayerNumber = (sbyte)PlayerIdExtensions.ToOriginal(field.GetPlayer());
                                            isDefenderHuman = GetEngine().StrategicMap.Players.GetPlayers(defenderPlayerNumber).PlayerType == PlayerType.Human;
                                        }

                                        if (isDefenderHuman)
                                        {
                                            _combatMode = ArmyCombatMoveTokenEventMode.RequestingCombatType;
                                        }
                                        else
                                        {
                                            _combatType = CombatType.Fast;
                                            _combatMode = ArmyCombatMoveTokenEventMode.SetupReady;
                                        }

                                        break;
                                    default:
                                        {
                                            // { The original tests the always-available case before the human-only case. }
                                            _combatType = CombatType.Fast;
                                            _combatMode = ArmyCombatMoveTokenEventMode.SetupReady;
                                        }

                                        break;
                                }
                            }
                            else
                            {
                                _combatType = CombatType.Fast;
                                _combatMode = ArmyCombatMoveTokenEventMode.SetupReady;
                            }
                        }
                        else
                        {
                            _combatType = CombatType.Fast;
                            _combatMode = ArmyCombatMoveTokenEventMode.SetupReady;
                        }
                    }
                }
            }
        }
        else
        {
            _combatMode = ArmyCombatMoveTokenEventMode.SetupReady;
        }

        if (_combatMode == ArmyCombatMoveTokenEventMode.RequestingCombatType || (_combatType == CombatType.Tactical && _combatMode == ArmyCombatMoveTokenEventMode.SetupReady))
        {
            (bool areDefendersAvailable, bool isAnyHumanInvolved) = ProbeCombatParties();
            if (!areDefendersAvailable || !isAnyHumanInvolved)
            {
                _combatType = CombatType.Fast;
                _combatMode = ArmyCombatMoveTokenEventMode.SetupReady;
            }
        }

        // { Original uses connection type here too. }
        CombatTypeRequestEventLog request;
        StrategicMap disableTurnTimerStrategicMap = GetEngine().StrategicMap;
        if (disableTurnTimerStrategicMap.ConnectionType == PlayerConnectionType.Network && _combatMode == ArmyCombatMoveTokenEventMode.RequestingCombatType)
        {
            disableTurnTimerStrategicMap.DisableTurnTimer();
            disableTurnTimerStrategicMap.AIExecutor.Lock();
            sbyte decidingPlayerNumber = disableTurnTimerStrategicMap.Players.GetPlayers(ArmyHexSprite.Army.Player).PlayerType == PlayerType.Human
                ? (sbyte)PlayerIdExtensions.ToOriginal(ArmyHexSprite.Army.Player) : (sbyte)PlayerIdExtensions.ToOriginal(field.GetPlayer());

            StrategicMap localStrategicMap = GetEngine().StrategicMap;
            if (localStrategicMap.TokenManager.GetTokenControl(PlayerId.FromOriginal(decidingPlayerNumber)).Local())
            {
                localStrategicMap.TokenManager.GetTokenControl(PlayerId.FromOriginal(decidingPlayerNumber)).ClearEvents();
            }

            StrategicMap activateTokenControlStrategicMap = GetEngine().StrategicMap;
            activateTokenControlStrategicMap.TokenManager.TokenExecutor.HoldTokenControl = true;
            activateTokenControlStrategicMap.TokenManager.TokenExecutor.ActivateTokenControl(decidingPlayerNumber);
            if (PlayerIdExtensions.ToOriginal(GetEngine().StrategicMap.SeatedPlayer) == decidingPlayerNumber)
            {
                request = RefCountedInitialization.Run(
                    () => new CombatTypeRequestEventLog(null, holder: CreationHolder()),
                    initialize: built =>
                    {
                        built.AttackerPlayer = (sbyte)PlayerIdExtensions.ToOriginal(ArmyHexSprite.Army.Player);
                        built.DefenderPlayer = (sbyte)PlayerIdExtensions.ToOriginal(field.GetPlayer());
                        built.Location = new MapCoordinate((sbyte)field.HexX, (sbyte)field.HexY, (sbyte)field.HexLevel);
                        built.SetTokenEvent(this);
                        built.CreateNewMove = true;
                        built.ArmyId = ArmyHexSprite.Army.CreateId(Selection);
                    });
                RefCountedInitialization.HandOffAndRelease(request, handOff: () =>
                {
                    if (GetEngine().Registry.GetCombatResolveMode() == GameSettings.CombatResolveMode.Choose)
                    {
                        StrategicMap toOriginalStrategicMap = GetEngine().StrategicMap;
                        if (PlayerIdExtensions.ToOriginal(toOriginalStrategicMap.SeatedPlayer) != request.AttackerPlayer)
                        {
                            int hexLevel = ArmyHexSprite.HexLevel;
                            int hexY = ArmyHexSprite.HexY;
                            int hexX = ArmyHexSprite.HexX;
                            toOriginalStrategicMap.CenterViewTo(hexX, hexY, hexLevel);
                        }

                        FinishMove();
                        ArmyHexSprite = null;
                        GetEngine().StrategicMap.TriggerTypedExecuteEventLog(request, immediate: false, done: RequestCombatTypeCallback);
                    }
                    else
                    {
                        FinishMove();
                        ArmyHexSprite = null;
                        if (GetEngine().Registry.GetCombatResolveMode() == GameSettings.CombatResolveMode.AlwaysTacticalBattle)
                        {
                            request.Select(CombatType.Tactical);
                        }
                        else
                        {
                            request.Select(CombatType.Fast);
                        }

                        RequestCombatTypeCallback(request);
                    }
                });
            }
            else
            {
                FinishMove();
                ArmyHexSprite = null;
            }

            _combatMode = ArmyCombatMoveTokenEventMode.CancelCombat;
        }

        NewTurnEventLog log;
        if (_combatMode == ArmyCombatMoveTokenEventMode.RequestingCombatType && GetEngine().StrategicMap.RequestCombatType && GetEngine().StrategicMap.Players.GetPlayers(ArmyHexSprite.Army.Player).PlayerType != PlayerType.Human)
        {
            log = RefCountedInitialization.Run(
                () => new NewTurnEventLog(null, holder: CreationHolder()),
                initialize: built =>
                {
                    built.TurnPlayer = field.GetPlayer();
                    built.Mode = NewTurnEventLogMode.Dialog;
                    built.DialogStyle = NewTurnEventLogDialogStyles.Closeable;
                    built.Text = AbilityRules.TranslateResourceString(GetEngine(), S: s_youAreBeingAttackedText);
                });
            RefCountedInitialization.HandOffAndRelease(log, handOff: () => GetEngine().StrategicMap.TriggerTypedExecuteEventLog(log, immediate: false, done: ShowHotSeatPlayerCallback));
        }
        else
        {
            if (_combatMode == ArmyCombatMoveTokenEventMode.SetupReady && _combatType == CombatType.Tactical && GetEngine().StrategicMap.RequestCombatType && GetEngine().StrategicMap.Players.GetPlayers(ArmyHexSprite.Army.Player).PlayerType != PlayerType.Human)
            {
                _combatMode = ArmyCombatMoveTokenEventMode.SetupHotSeat;
                log = RefCountedInitialization.Run(
                    () => new NewTurnEventLog(null, holder: CreationHolder()),
                    initialize: built =>
                    {
                        built.TurnPlayer = field.GetPlayer();
                        built.Mode = NewTurnEventLogMode.Dialog;
                        built.DialogStyle = NewTurnEventLogDialogStyles.Closeable;
                        built.Text = AbilityRules.TranslateResourceString(GetEngine(), S: s_youAreBeingAttackedText);
                    });
                RefCountedInitialization.HandOffAndRelease(log, handOff: () => GetEngine().StrategicMap.TriggerTypedExecuteEventLog(log, immediate: false, done: ShowHotSeatPlayerCallback));
            }
        }

        if (_combatMode == ArmyCombatMoveTokenEventMode.RequestingCombatType)
        {
            ArmyHexSprite.PauseMove();
            request = RefCountedInitialization.Run(
                () => new CombatTypeRequestEventLog(null, holder: CreationHolder()),
                initialize: built =>
                {
                    built.AttackerPlayer = (sbyte)PlayerIdExtensions.ToOriginal(ArmyHexSprite.Army.Player);
                    built.DefenderPlayer = (sbyte)PlayerIdExtensions.ToOriginal(field.GetPlayer());
                    built.Location = new MapCoordinate((sbyte)field.HexX, (sbyte)field.HexY, (sbyte)field.HexLevel);
                    StrategicMap centerViewToStrategicMap = GetEngine().StrategicMap;
                    if (PlayerIdExtensions.ToOriginal(centerViewToStrategicMap.SeatedPlayer) != built.AttackerPlayer)
                    {
                        int hexLevel = ArmyHexSprite.HexLevel;
                        int hexY = ArmyHexSprite.HexY;
                        int hexX = ArmyHexSprite.HexX;
                        centerViewToStrategicMap.CenterViewTo(hexX, hexY, hexLevel);
                    }
                });
            RefCountedInitialization.HandOffAndRelease(request, handOff: () => GetEngine().StrategicMap.TriggerTypedExecuteEventLog(request, immediate: false, done: RequestCombatTypeCallback));
        }
    }

    // MoveT.PAS:2696. The probe fills the parties the same way ExecuteCombat does next.
    // An empty walled city has no defender-side object, so the caller stores a fast battle.
    // PlayerTypeInvolved runs only when a defender is present, matching the original test.
    internal (bool DefendersAvailable, bool HumanInvolved) ProbeCombatParties()
    {
        Battle battle = new(null) { Holder = CreationHolder() };
        try
        {
            MapField field = GetMapField(Path[0].Location);
            PathStep destination = Path[0];
            int attackerX = ArmyHexSprite.HexX;
            int attackerY = ArmyHexSprite.HexY;
            int attackerMapLevel = ArmyHexSprite.HexLevel;
            sbyte defenderPlayerNumber = (sbyte)PlayerIdExtensions.ToOriginal(field.GetPlayer());
            int defenderRelation = field.GetIndependentRelation();
            _ = battle.Setup(
                (byte)PlayerIdExtensions.ToOriginal(ArmyHexSprite.Army.Player),
                attackerRelation: ((sbyte)ArmyHexSprite.Army.IndependentRelation).TruncateToByte(),
                attackerX: attackerX,
                attackerY: attackerY,
                attackerL: attackerMapLevel,
                defenderPlayer: (byte)defenderPlayerNumber,
                defenderRelation: defenderRelation,
                x: destination.Location.X,
                y: destination.Location.Y,
                L: destination.Location.MapLevel,
                logActions: false);
            if (field.Ask<City, bool>((city, visit) => city.InitializeCombat(battle, attacker: ArmyHexSprite, visit: visit)) is null)
            {
                battle.InitializeDefaultArmies(ArmyHexSprite.Army, attackerX, attackerY, L: attackerMapLevel);
            }

            bool areDefendersAvailable = battle.DefendersAvailable();
            bool isHumanInvolved = areDefendersAvailable && battle.PlayerTypeInvolved(PlayerTypes.Human);
            return (areDefendersAvailable, isHumanInvolved);
        }
        finally
        {
            battle.Dispose();
        }
    }

    // MoveT.PAS:2801
    public void CombatExecuted(Battle combat)
    {
        if (combat is not FastBattle)
        {
            ArmyHexSprite? armyHexSprite;
            if (combat.CombatResult == CombatResult.Victory)
            {
                StrategicMap strategicMap = GetEngine().StrategicMap;
                armyHexSprite = strategicMap.MapContainer.GetField(combat.CombatData.AttackerLocation.X, combat.CombatData.AttackerLocation.Y, combat.CombatData.AttackerLocation.MapLevel).GetArmyHexSprite();
                if (armyHexSprite is not null)
                {
                    Army? army = armyHexSprite.Army;
                    int selection = 0;
                    for (int i = army.Units.Count - 1; i >= 0; i--)
                    {
                        selection = (selection << 1).TruncateToByte();
                        if (army.Units.GetUnit(i).UnitStatus.Contains(UnitStatuses.Moving))
                        {
                            selection |= 1;
                            Troop? troop = army.Units.GetUnit(i);
                            army.Units.GetUnit(i).UnitStatus = troop.UnitStatus & ~UnitStatuses.Moving;
                        }
                    }

                    if (selection != 0)
                    {
                        MapField field = strategicMap.MapContainer.GetField(combat.CombatData.Location.X, combat.CombatData.Location.Y, combat.CombatData.Location.MapLevel);
                        MoveArmyTokenEvent? move;
                        if (field.GetPlayer() == armyHexSprite.Army.Player)
                        {
                            move = CreateArmyMoveMapCoordinateTokenEvent(armyHexSprite, selection, combat.CombatData.Location.X, combat.CombatData.Location.Y, mapLevel: combat.CombatData.Location.MapLevel, action: MoveAction.Normal);
                        }
                        else if (!GateSwitches.EmulateOriginalBugs && field.GetArmyHexSprite() is not null)
                        {
                            // A unit that an ally took stands there, and the winners stay (deviations.md section 220).
                            move = null;
                        }
                        else
                        {
                            ArmyCombatMoveTokenEvent? combatMove = CreateCombatMoveMapCoordinateTokenEvent(armyHexSprite, selection: selection, x: combat.CombatData.Location.X, y: combat.CombatData.Location.Y, mapLevel: combat.CombatData.Location.MapLevel);
                            combatMove?._ignoreDefenders = true;

                            move = combatMove;
                        }

                        if (move is not null)
                        {
                            RefCountedInitialization.HandOffAndRelease(move, handOff: () => GetEngine().StrategicMap.TokenManager.TokenExecutor.AddSystemEvent(move));
                        }
                    }
                }
            }
            else
            {
                StrategicMap engineStrategicMap = GetEngine().StrategicMap;
                armyHexSprite = engineStrategicMap.MapContainer.GetField(combat.CombatData.AttackerLocation.X, combat.CombatData.AttackerLocation.Y, combat.CombatData.AttackerLocation.MapLevel).GetArmyHexSprite();
                if (armyHexSprite is not null)
                {
                    foreach (Troop? troop in armyHexSprite.Army.Units.Reverse())
                    {
                        troop.UnitStatus &= ~UnitStatuses.Moving;
                    }

                    if (armyHexSprite.Army.Player == engineStrategicMap.SeatedPlayer)
                    {
                        engineStrategicMap.SelectedArmy.Select(armyHexSprite);
                    }
                }
            }

            StrategicMap toOriginalStrategicMap = GetEngine().StrategicMap;
            if (toOriginalStrategicMap.RequestCombatType && combat.CombatData.Players.GetPlayers(combat.CombatData.AttackerPlayer).Player != PlayerIdExtensions.ToOriginal(toOriginalStrategicMap.SeatedPlayer))
            {
                RestoreHotSeatMode();
            }

            GetEngine().StrategicMap.SynchronizeBegin();
            // The battle creates its logbook in its constructor.
            DistributeCombatEvent(combat.Logbook!, execute: false);
            GetEngine().StrategicMap.SynchronizeEnd();
        }
    }

    // MoveT.PAS:3019
    public MoveStatus ExecuteLastMove()
    {
        if (GetMapField(Path[MoveIndex - 1].Location).FindOwnedChild(ArmyHexSprite.ClassId) is null)
        {
            MapField mapField = GetMapField(Path[MoveIndex - 1].Location);
            PathStep step = Path[MoveIndex - 1];
            _ = ArmyHexSprite.MoveTo(mapField, step.MoveCost);
            ArmyHexSprite = null;
        }
        else
        {
            ArmyHexSprite.CancelMove();
        }

        return MoveStatus.Done;
    }

    private static readonly string s_youAreBeingAttackedText = "You're being attacked!";

    private static void DistributeCombatEvent(CombatLogbook logbook, bool execute)
    {
        CombatData finalData = logbook.FinalData;
        int playerNumber = 1;
        for (int lastPlayerNumber = logbook.GetEngine().StrategicMap.Players.GetCount() - 1; playerNumber <= lastPlayerNumber; playerNumber++)
        {
            if (logbook.GetEngine().StrategicMap.VisibleForPlayer(finalData.Location.X, finalData.Location.Y, finalData.Location.MapLevel, player: PlayerId.FromOriginal((sbyte)playerNumber)) || logbook.InitialData.Players.IndexOfPlayer((byte)playerNumber) != -1)
            {
                // The initialize step below sets it.
                EventLogbook playerLogbook = null!;
                CombatEventLog combatEventLog = RefCountedInitialization.Run(
                    () => new CombatEventLog(null, holder: logbook),
                    initialize: built =>
                    {
                        built.SetCombatLogbook(logbook);
                        playerLogbook = logbook.GetEngine().StrategicMap.Players.GetPlayers(playerNumber).EventLogbook;
                    });
                RefCountedInitialization.HandOffAndRelease(combatEventLog, handOff: () =>
                {
                    playerLogbook.AddEvent(combatEventLog);
                    if (execute && playerNumber == PlayerIdExtensions.ToOriginal(logbook.GetEngine().StrategicMap.SeatedPlayer) && logbook.GetEngine().StrategicMap.Players.GetPlayers(playerNumber).PlayerType == PlayerType.Human && logbook.FinalData.CombatResult != 6)
                    {
                        _ = combatEventLog.Execute(immediate: false, trigger: ExecuteTrigger.Event, done: null);
                    }
                });
            }
        }
    }

    private static MoveArmyTokenEvent? CreateArmyMoveMapCoordinateTokenEvent(ArmyHexSprite armyHexSprite, int selection, int x, int y, int mapLevel, MoveAction action)
    {
        MoveArmyTokenEvent? result = null;
        MoveControlSettings moveControlSettings = CreateMoveControlSettings(armyHexSprite, selection: selection, x: x, y: y, mapLevel: mapLevel);
        RefCountedInitialization.HandOffAndRelease(moveControlSettings, handOff: () => result = (moveControlSettings.Path.Count == 0) ? null : ArmyHexSprite.CreateArmyMoveTokenEvent(armyHexSprite, selection: selection, path: moveControlSettings.Path, action: action, mode: ArmyMoveModes.None));
        return result;
    }

    private static ArmyCombatMoveTokenEvent? CreateCombatMoveMapCoordinateTokenEvent(ArmyHexSprite armyHexSprite, int selection, int x, int y, int mapLevel)
    {
        ArmyCombatMoveTokenEvent? result = null;
        MoveControlSettings moveControlSettings = CreateMoveControlSettings(armyHexSprite, selection: selection, x: x, y: y, mapLevel: mapLevel);
        RefCountedInitialization.HandOffAndRelease(moveControlSettings, handOff: () => result = (moveControlSettings.Path.Count == 0) ? null : ArmyHexSprite.CreateArmyCombatMoveTokenEvent(armyHexSprite, selection: selection, path: moveControlSettings.Path, mode: ArmyMoveModes.None));
        return result;
    }

    private static MoveControlSettings CreateMoveControlSettings(ArmyHexSprite armyHexSprite, int selection, int x, int y, int mapLevel)
    {
        return RefCountedInitialization.Run(
            () => new MoveControlSettings(null),
            initialize: built =>
            {
                built.Holder = armyHexSprite;
                int hexLevel = armyHexSprite.HexLevel;
                int hexY = armyHexSprite.HexY;
                built.SetSourcePosition(armyHexSprite.HexX, hexY, hexLevel);
                built.Player = armyHexSprite.Army.Player;
                built.ArmyHexSprite = armyHexSprite;
                built.Selection = selection;
                built.SetDestinationPosition(x, y, mapLevel);
                _ = built.MovePointTable;
                MovePointTable movePointTable = armyHexSprite.Army.CreateMovePointTable(selection);
                built.MovePointTable = movePointTable;
                armyHexSprite.GetEngine().StrategicMap.MoveControl.ProcessMove(built);
            });
    }
}

public enum ArmyCombatMoveTokenEventMode : byte
{
    Moving = 0, RequestingCombatType = 1, SetupReady = 2, CombatExecuted = 3, CancelCombat = 4, SetupHotSeat = 5, RestoringHotSeat = 6
}
