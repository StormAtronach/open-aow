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
        int defender = PlayerIdExtensions.ToOriginal(field.GetPlayer());
        MapField? source = ArmyHexSprite.Owner;
        ArmyHexSprite.SetOwner(null);
        ArmyHexSprite? otherArmyHexSprite = source.GetArmyHexSprite();
        ArmyHexSprite.SetOwner(source);
        foreach (Troop? troop2 in ArmyHexSprite.Army.Units)
        {
            if ((Selection & 1) != 0)
            {
                Troop? unit = troop2;
                troop2.UnitStatus = unit.UnitStatus | UnitStatuses.Moving;
            }
            else
            {
                Troop? unit = troop2;
                troop2.UnitStatus = unit.UnitStatus & ~UnitStatuses.Moving;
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
                for (int i = otherArmyHexSprite.Army.Units.Count - 1; i >= 0; i--)
                {
                    Troop? troop = otherArmyHexSprite.Army.Units.GetUnit(i);
                    troop.UnitStatus &= ~UnitStatuses.Moving;
                    // An activated army can refuse this merge. SetOwner has already cleared the old owner.
                    if (!ArmyHexSprite.Army.AddUnit(troop))
                    {
                        troop.RetireForLeavePlay();
                    }
                }

                ArmyHexSprite armyHexSprite3 = ArmyHexSprite;
                armyHexSprite3.Army.Mode = ArmyHexSprite.Army.Mode & ~ArmyModes.DisableTerrainValidation;
                ArmyHexSprite = armyHexSprite3;
            }
        }

        ArmyHexSprite.CancelMove();
        StrategicMap strategicMap = GetEngine().StrategicMap;
        CombatResult combatResult;
        using (strategicMap.LockGameOverEvent())
        {
            Battle combat = _combatType == CombatType.Fast ? strategicMap.CreateCombat(FastBattle.ClassId) : GetEngine().StrategicMap.CreateCombat(TacticalBattle.ClassId);

            int hexY = ArmyHexSprite.HexY;
            int hexLevel = ArmyHexSprite.HexLevel;
            sbyte player = (sbyte)PlayerIdExtensions.ToOriginal(field.GetPlayer());
            int independentRelation = field.GetIndependentRelation();
            PathStep item = Path[0];
            PathStep fPathItem = Path[0];
            PathStep item2 = Path[0];
            int hexX = ArmyHexSprite.HexX;
            _ = combat.Setup((byte)PlayerIdExtensions.ToOriginal(ArmyHexSprite.Army.Player), attackerRelation: ((sbyte)ArmyHexSprite.Army.IndependentRelation).TruncateToByte(), hexX, hexY, attackerL: hexLevel, defenderPlayer: (byte)player, defenderRelation: independentRelation, item.Location.X, fPathItem.Location.Y, L: item2.Location.MapLevel, logActions: _combatType == CombatType.Fast);
            combat.SetExecutedHandler(CombatExecuted);
            if (field.Ask<City, bool>((city, visit) => city.InitializeCombat(combat, attacker: ArmyHexSprite, visit: visit)) is null)
            {
                int fArmyHexSpriteHexLevel = ArmyHexSprite.HexLevel;
                int fArmyHexSpriteHexY = ArmyHexSprite.HexY;
                int fArmyHexSpriteHexX = ArmyHexSprite.HexX;
                combat.InitializeDefaultArmies(ArmyHexSprite.Army, fArmyHexSpriteHexX, fArmyHexSpriteHexY, L: fArmyHexSpriteHexLevel);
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
                    if (engineStrategicMap.RequestCombatType && PlayerIdExtensions.ToOriginal(engineStrategicMap.SeatedPlayer) == defender)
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

                bool condition = combatResult != CombatResult.NoDefenders;
                if (condition)
                {
                    PathStep item3 = Path[0];
                    PathStep item4 = Path[0];
                    PathStep item5 = Path[0];
                    StrategicMap visibleForPlayerStrategicMap = GetEngine().StrategicMap;
                    condition = visibleForPlayerStrategicMap.VisibleForPlayer(item5.Location.X, item4.Location.Y, item3.Location.MapLevel, player: visibleForPlayerStrategicMap.SeatedPlayer);
                }

                if (condition)
                {
                    ImageSequenceAnimation animation = new(null) { Holder = CreationHolder() };
                    animation.SetImageSequence(GetEngine().GamePack.ImageSequences.ImageSequences[22]);
                    PathStep item3 = Path[0];
                    PathStep item4 = Path[0];
                    PathStep item5 = Path[0];
                    _ = GetEngine().StrategicMap.PlaceHex(animation, item5.Location.X, item4.Location.Y, L: item3.Location.MapLevel);
                }

                GetEngine().StrategicMap.DestroyCombat();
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
                bool moved;
                ArmyHexSprite armyHexSprite;
                using (ArmyHexSprite.Army.BeginUpdate())
                {
                    armyHexSprite = new ArmyHexSprite(null) { Holder = CreationHolder() };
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
                                Troop? fArmyUnit = ArmyHexSprite.Army.Units.GetUnit(i);
                                _ = armyHexSprite.Army.AddUnit(fArmyUnit);
                            }
                        }
                    }

                    moved = armyHexSprite.Army.Units.Count != 0;
                    if (moved)
                    {
                        PathStep item3 = Path[MoveIndex];
                        PathStep item4 = Path[MoveIndex];
                        PathStep item5 = Path[MoveIndex];
                        _ = armyHexSprite.PlacePrivate(GetEngine().StrategicMap.MapContainer, item5.Location.X, item4.Location.Y, hexLevel: item3.Location.MapLevel);
                        if (ArmyHexSprite.GetSelected())
                        {
                            GetEngine().StrategicMap.Selection.UnselectLocation();
                            GetEngine().StrategicMap.Selection.SelectLocationHexSprite(armyHexSprite);
                        }
                    }

                    ArmyHexSprite armyHexSprite4 = ArmyHexSprite;
                    armyHexSprite4.Army.Mode = ArmyHexSprite.Army.Mode & ~ArmyModes.Moving;
                    ArmyHexSprite = armyHexSprite4;
                }

                if (moved)
                {
                    ArmyHexSprite movedArmyHexSprite = armyHexSprite;
                    ArmyHexSprite = movedArmyHexSprite;
                    movedArmyHexSprite.Army.Mode |= ArmyModes.Moving;
                    Selection = 255;
                    if (combatResult is CombatResult.Victory or CombatResult.NoDefenders || base.CanMoveNext())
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

    // The game stores a fast battle when the probe finds no defender (MoveT.PAS:2710).
    // A test mode asks for a tactical battle only when that probe finds one.
    // An empty walled city stays a fast capture.
    // The human clause stays in SetupCombat. Test modes exist to run a CPU battle the game resolves fast.
    private bool TestModeSelectsTactical() => (HeadlessHooks.Tactical || FrameFixtureInputs.Tactical) && (HeadlessHooks.TacticalBattles == 0 || HeadlessHooks.TacticalSelections < HeadlessHooks.TacticalBattles) && ProbeCombatParties().DefendersAvailable;
}
