using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Draw.Animations;
using Aow.Game.Events;
using Aow.Game.Host;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Rtl;
using Aow.Rtl.Host;

namespace Aow.Game.Commands;

public partial class ArmyCombatMoveTokenEvent
{
    public void ExecuteCombat()
    {
        if (TestModeSelectsTactical())
        {
            _combatType = CombatType.Tactical;
            HeadlessHooks.TacticalSelections++;
        }
        MapField field = GetMapField(Path[0].Location);
        int defenderPlayerNumber = PlayerIdExtensions.ToOriginal(field.GetPlayer());
        MapField? source = ArmyHexSprite.Owner;
        ArmyHexSprite.SetOwner(null);
        ArmyHexSprite? otherArmyHexSprite = source.GetArmyHexSprite();
        ArmyHexSprite.SetOwner(source);
        foreach (Troop? ownTroop in ArmyHexSprite.Army.Units)
        {
            if ((Selection & 1) != 0)
            {
                Troop? unit = ownTroop;
                ownTroop.UnitStatus = unit.UnitStatus | UnitStatuses.Moving;
            }
            else
            {
                Troop? unit = ownTroop;
                ownTroop.UnitStatus = unit.UnitStatus & ~UnitStatuses.Moving;
            }

            Selection >>>= 1;
        }

        if (otherArmyHexSprite is not null)
        {
            using (ArmyHexSprite.Army.BeginUpdate())
            {
                ArmyHexSprite armyHexSprite2 = ArmyHexSprite;
                armyHexSprite2.Army.Mode = ArmyHexSprite.Army.Mode | ArmyModes.DisableTerrainValidation;
                ArmyHexSprite = armyHexSprite2;
                try
                {
                    for (int i = otherArmyHexSprite.Army.Units.Count - 1; i >= 0; i--)
                    {
                        Troop? troop = otherArmyHexSprite.Army.Units.GetUnit(i);
                        troop.UnitStatus &= ~UnitStatuses.Moving;
                        // An activated army can refuse this merge. SetOwner has already cleared the old owner.
                        if (!ArmyHexSprite.Army.AddUnit(troop))
                        {
                            ArmyHexSprite.Army.RetireRefused(troop);
                        }
                    }
                }
                finally
                {
                    ArmyHexSprite armyHexSprite3 = ArmyHexSprite;
                    armyHexSprite3.Army.Mode = ArmyHexSprite.Army.Mode & ~ArmyModes.DisableTerrainValidation;
                    ArmyHexSprite = armyHexSprite3;
                }
            }
        }

        ArmyHexSprite.CancelMove();
        StrategicMap strategicMap = GetEngine().StrategicMap;
        CombatResult combatResult;
        using (strategicMap.LockGameOverEvent())
        {
            Battle combat = _combatType == CombatType.Fast ? strategicMap.CreateCombat(FastBattle.ClassId) : GetEngine().StrategicMap.CreateCombat(TacticalBattle.ClassId);

            try
            {
                int hexY = ArmyHexSprite.HexY;
                int hexLevel = ArmyHexSprite.HexLevel;
                sbyte defenderPlayerNumberForSetup = (sbyte)PlayerIdExtensions.ToOriginal(field.GetPlayer());
                int independentRelation = field.GetIndependentRelation();
                PathStep battleStepForX = Path[0];
                PathStep battleStepForY = Path[0];
                PathStep battleStepForLevel = Path[0];
                int hexX = ArmyHexSprite.HexX;
                _ = combat.Setup((byte)PlayerIdExtensions.ToOriginal(ArmyHexSprite.Army.Player), attackerRelation: ((sbyte)ArmyHexSprite.Army.IndependentRelation).TruncateToByte(), hexX, hexY, attackerL: hexLevel, defenderPlayer: (byte)defenderPlayerNumberForSetup, defenderRelation: independentRelation, battleStepForX.Location.X, battleStepForY.Location.Y, L: battleStepForLevel.Location.MapLevel, logActions: _combatType == CombatType.Fast);
                combat.SetExecutedHandler(CombatExecuted);
                if (field.Ask<City, bool>((city, visit) => city.InitializeCombat(combat, attacker: ArmyHexSprite, visit: visit)) is null)
                {
                    int armyHexLevel = ArmyHexSprite.HexLevel;
                    int armyHexY = ArmyHexSprite.HexY;
                    int armyHexX = ArmyHexSprite.HexX;
                    combat.InitializeDefaultArmies(ArmyHexSprite.Army, armyHexX, armyHexY, L: armyHexLevel);
                }

                combat.Initialize();
                combat.Activate();
                combatResult = combat.Execute();
                _combatMode = ArmyCombatMoveTokenEventMode.CombatExecuted;
                if (combatResult != CombatResult.Busy)
                {
                    combat.Deactivate();
                    combat.Finalize();
                    if (combat is FastBattle)
                    {
                        // The battle creates its logbook in its constructor.
                        DistributeCombatEvent(combat.Logbook!, execute: true);
                        StrategicMap engineStrategicMap = GetEngine().StrategicMap;
                        if (engineStrategicMap.RequestCombatType && PlayerIdExtensions.ToOriginal(engineStrategicMap.SeatedPlayer) == defenderPlayerNumber)
                        {
                            UserEventLog log = RefCountedInitialization.Run(
                                () => new UserEventLog(null, holder: CreationHolder()),
                                initialize: built =>
                                {
                                    built.Data = this;
                                });
                            // MoveT.PAS:2939 does these three after the trigger. deviations.md section 88.
                            StrategicMap lockStrategicMap = GetEngine().StrategicMap;
                            lockStrategicMap.AIExecutor.Lock();
                            _hotSeatGameOverLock = lockStrategicMap.LockGameOverEvent();
                            _combatMode = ArmyCombatMoveTokenEventMode.RestoringHotSeat;
                            try
                            {
                                RefCountedInitialization.HandOffAndRelease(log, handOff: () => engineStrategicMap.TriggerExecuteEventLog(log, immediate: false, done: RestoreHotSeatModeCallback));
                            }
                            catch (Exception)
                            {
                                GameOverEventLock? held = _hotSeatGameOverLock;
                                if (held is not null)
                                {
                                    _hotSeatGameOverLock = null;
                                    try
                                    {
                                        lockStrategicMap.AIExecutor.Unlock();
                                    }
                                    finally
                                    {
                                        held.Dispose();
                                    }

                                    _combatMode = ArmyCombatMoveTokenEventMode.CombatExecuted;
                                }
                                else if (_combatMode == ArmyCombatMoveTokenEventMode.RestoringHotSeat)
                                {
                                    _combatMode = ArmyCombatMoveTokenEventMode.CombatExecuted;
                                }

                                throw;
                            }
                        }
                    }

                    bool isVisible = combatResult != CombatResult.NoDefenders;
                    if (isVisible)
                    {
                        PathStep stepForLevel = Path[0];
                        PathStep stepForY = Path[0];
                        PathStep stepForX = Path[0];
                        StrategicMap visibleForPlayerStrategicMap = GetEngine().StrategicMap;
                        isVisible = visibleForPlayerStrategicMap.VisibleForPlayer(stepForX.Location.X, stepForY.Location.Y, stepForLevel.Location.MapLevel, player: visibleForPlayerStrategicMap.SeatedPlayer);
                    }

                    if (isVisible)
                    {
                        ImageSequenceAnimation animation = new(null) { Holder = CreationHolder() };
                        animation.SetImageSequence(GetEngine().GamePack.ImageSequences.ImageSequences[22]);
                        PathStep stepForLevel = Path[0];
                        PathStep stepForY = Path[0];
                        PathStep stepForX = Path[0];
                        _ = GetEngine().StrategicMap.PlaceHex(animation, stepForX.Location.X, stepForY.Location.Y, L: stepForLevel.Location.MapLevel);
                    }

                    GetEngine().StrategicMap.DestroyCombat();
                }
            }
            catch
            {
                // The next battle starts (docs/specs/deviations.md section 213), and every living unit is in an army
                // of its player on the map (section 260).
                strategicMap.EndFailedCombat();
                TeardownSequence.RunRelease(name: "failed battle move", release: StopAfterFailedCombat);
                throw;
            }
        }

        if (combatResult != CombatResult.Busy)
        {
            ArmyHexSprite = GetMapField(Path[MoveIndex].Location).GetArmyHexSprite();
            if (ArmyHexSpriteOrNull is not null && combatResult is CombatResult.CannotInflictDamage or (>= CombatResult.Undecided and <= CombatResult.Fled))
            {
                FinishMove();
                ArmyHexSprite = null;
            }

            if (ArmyHexSpriteOrNull is not null)
            {
                ArmyHexSprite.CancelMove();
                bool hasMoved;
                ArmyHexSprite armyHexSprite;
                using (ArmyHexSprite.Army.BeginUpdate())
                {
                    armyHexSprite = new ArmyHexSprite(null) { Holder = CreationHolder() };
                    try
                    {
                        using (armyHexSprite.Army.BeginUpdate())
                        {
                            armyHexSprite.Army.AssignSettings(ArmyHexSprite.Army);
                            armyHexSprite.Direction = ArmyHexSprite.Direction;
                            armyHexSprite.Army.SetPlayer(ArmyHexSprite.Army.Player);
                            for (int i = ArmyHexSprite.Army.Units.Count - 1; i >= 0; i--)
                            {
                                if (ArmyHexSprite.Army.Units.GetUnit(i).UnitStatus.Contains(UnitStatuses.Moving))
                                {
                                    Troop? unit = ArmyHexSprite.Army.Units.GetUnit(i);
                                    ArmyHexSprite.Army.Units.GetUnit(i).UnitStatus = unit.UnitStatus & ~UnitStatuses.Moving;
                                    Troop? movedTroop = ArmyHexSprite.Army.Units.GetUnit(i);
                                    _ = armyHexSprite.Army.AddUnit(movedTroop);
                                }
                            }
                        }

                        hasMoved = armyHexSprite.Army.Units.Count != 0;
                        if (hasMoved)
                        {
                            PathStep stepForLevel = Path[MoveIndex];
                            PathStep stepForY = Path[MoveIndex];
                            PathStep stepForX = Path[MoveIndex];
                            _ = armyHexSprite.PlacePrivate(GetEngine().StrategicMap.MapContainer, stepForX.Location.X, stepForY.Location.Y, hexLevel: stepForLevel.Location.MapLevel);
                            if (ArmyHexSprite.GetSelected())
                            {
                                GetEngine().StrategicMap.Selection.UnselectLocation();
                                GetEngine().StrategicMap.Selection.SelectLocationHexSprite(armyHexSprite);
                            }
                        }
                    }
                    catch
                    {
                        armyHexSprite.GiveUnitsBack(ArmyHexSprite.Army);
                        throw;
                    }

                    ArmyHexSprite armyHexSprite4 = ArmyHexSprite;
                    armyHexSprite4.Army.Mode = ArmyHexSprite.Army.Mode & ~ArmyModes.Moving;
                    ArmyHexSprite = armyHexSprite4;
                }

                if (hasMoved)
                {
                    ArmyHexSprite movedArmyHexSprite = armyHexSprite;
                    ArmyHexSprite = movedArmyHexSprite;
                    movedArmyHexSprite.Army.Mode |= ArmyModes.Moving;
                    Selection = 255;
                    if ((combatResult is CombatResult.Victory or CombatResult.NoDefenders && IsWonHexOpen(field)) || base.CanMoveNext())
                    {
                        int direction = GetDirection(MoveIndex);
                        _ = (sbyte)ArmyHexSprite.MoveFirst(direction, instant: false);
                        ArmyHexSprite.SetMoveStatus(50);
                    }
                    else
                    {
                        FinishMove();
                        ArmyHexSprite = null;
                        return;
                    }
                }
                else
                {
                    // { The original drops the empty new army without freeing it. }
                    ArmyHexSprite = null;
                }
            }
        }
        else
        {
            ArmyHexSprite = null;
            FinishMove();
        }
    }

    private void StopAfterFailedCombat()
    {
        try
        {
            ArmyHexSprite = GetMapField(Path[MoveIndex].Location).GetArmyHexSprite();
            FinishMove();
        }
        finally
        {
            ArmyHexSprite = null;
        }
    }

    // A unit that changed sides in the battle can stand on the hex of the battle. The original moves the
    // winners in without a test, and two armies share the hex. The port asks the test of an ordinary move
    // then, so winners that do not fit beside it stay where they are (deviations.md section 220).
    private bool IsWonHexOpen(MapField field) => GateSwitches.EmulateOriginalBugs || GetNoneMovingArmyHexSprite(field) is null;

    // The game stores a fast battle when the probe finds no defender (MoveT.PAS:2710).
    // A test mode asks for a tactical battle only when that probe finds one.
    // An empty walled city stays a fast capture.
    // The human clause stays in SetupCombat. Test modes exist to run a CPU battle the game resolves fast.
    private bool TestModeSelectsTactical() => (HeadlessHooks.Tactical || FrameFixtureInputs.Tactical) && (HeadlessHooks.TacticalBattles == 0 || HeadlessHooks.TacticalSelections < HeadlessHooks.TacticalBattles) && ProbeCombatParties().DefendersAvailable;
}
