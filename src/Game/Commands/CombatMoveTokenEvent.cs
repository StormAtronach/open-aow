// Translated from CombatTE.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Engine.Nodes;

using Aow.Game.Combat;
using Aow.Game.Combat.Actions;

using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;

using Aow.Game.World.Map;
using Aow.Game.World.Movement;

using Aow.Rtl;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiRandom;

namespace Aow.Game.Commands;

public class CombatMoveTokenEvent(CustomNode? owner) : MoveTokenEvent(owner)
{

    // CombatTE.pas:206
    public new const int ClassId = 2_236_416;

    // Validate finds the unit, and the event ends when it finds none.
    public TacticalBattleUnit Unit { get; private set; } = null!;
    public int Delay { get; protected set; }

    // Validate creates the list with the unit. Dispose runs before that and tests the list. A reader
    // of the move uses ! because Validate has stored the list.
    private List<TacticalBattleUnit>? _objects = null;

    // The unit that the last step of the move strikes or uses its ability on. The start step sets it. A
    // reader that runs without one asks PreviousUnitOrNull.
    [AllowNull]
    public TacticalBattleUnit PreviousUnit { get => field!; protected set; }
    public TacticalBattleUnit? PreviousUnitOrNull => PreviousUnit;

    private TacticalBattleUnit? _freeStrikeUnit;
    private int _neighbour;

    public TokenStep Step { get; protected set; }
    // The strike in hand. The step that starts a strike creates it, and the steps up to its end read it.
    // A reader that runs between two strikes asks StrikeOrNull.
    [AllowNull]
    public StrikeCombatAction Strike { get => field!; protected set; }
    public StrikeCombatAction? StrikeOrNull => Strike;

    // CombatTE.pas:214
    public override void Dispose()
    {
        _objects?.Clear();

        base.Dispose();
    }

    // CombatTE.pas:209
    public override MapField GetMapField(MapCoordinate location) => GetEngine().CombatMap.MapContainer.GetField(location.X, location.Y, 0);

    // CombatTE.pas:234
    public override bool Validate()
    {
        _ = base.Validate();
        int index = Path.Count - 1;
        MapField mapField = GetMapField(Path[index].Location);
        TacticalBattleUnitHexSprite? hexSprite = mapField.FindOwnedChild<TacticalBattleUnitHexSprite>(TacticalBattleUnitHexSprite.ClassId);
        if (hexSprite is not null)
        {
            _objects = [];
            Unit = hexSprite.Unit;
            return true;
        }
        else
        {
            return false;
        }
    }

    // CombatTE.pas:299
    public override MoveStatus DefaultMove()
    {
        MapField? mapField;
        void CheckFreeStrike()
        {
            if (Unit.GetEnabled() && _freeStrikeUnit is null)
            {
                mapField = Unit.UnitHexSprite.Owner;
                int hexNumber = _neighbour + 1;
                int hexX = default;
                int hexY = default;
                while (hexNumber <= 6)
                {
                    int unitHexY = Unit.UnitHexSprite.HexY;
                    HexGeometry.CenterHexNumberToHex(Unit.UnitHexSprite.HexX, unitHexY, hexNumber, ref hexX, ref hexY);
                    TacticalBattleUnitHexSprite? hexSprite = GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(hexX, hexY).FindOwnedChild<TacticalBattleUnitHexSprite>(TacticalBattleUnitHexSprite.ClassId);
                    // The original passes over a unit that still plays the hit of the last event, and whether it does
                    // differs between the machines of a network game (deviations.md section 230).
                    if (hexSprite is not null && PreviousUnit != hexSprite.Unit && hexSprite.Unit.GetEnabled() && !hexSprite.Unit.GetLocked() && CombatObject.MeleeDamageTypes(hexSprite.Unit) != DamageTypes.None && hexSprite.Unit.Side != Unit.Side && (!GateSwitches.EmulateOriginalBugs || hexSprite.Action == TacticalBattleUnitHexSprite.SpriteAction.Move) && hexSprite.Unit.GetAbilityEnabled(AbilityId.Flying) == Unit.GetAbilityEnabled(AbilityId.Flying))
                    {
                        _neighbour = hexNumber.TruncateToSByte();
                        _freeStrikeUnit = hexSprite.Unit;
                        hexX = 0;
                        int last = _objects!.Count - 1;
                        for (; hexX <= last; hexX += 1)
                        {
                            if (_objects![hexX] == _freeStrikeUnit)
                            {
                                _freeStrikeUnit = null;
                            }
                        }

                        if (_freeStrikeUnit is not null)
                        {
                            hexNumber = 6;
                            Step = TokenStep.Start;
                        }
                    }

                    hexNumber++;
                }

                if (_freeStrikeUnit is null)
                {
                    _neighbour = 0;
                }
                else
                {
                    _objects!.Add(_freeStrikeUnit);
                }
            }
        }

        MoveStatus result = MoveStatus.Moving;
        bool reported = false;
        bool strikeReleased = false;
        bool activationSpent = false;
        bool moveCancelled = false;
        bool selectionCleared = false;
        try
        {
            if (_freeStrikeUnit is not null)
            {
                result = MoveStatus.Moving;
                switch (Step)
                {
                    case TokenStep.Start:
                        try
                        {
                            Unit.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.Busy);
                            _freeStrikeUnit.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.StepUp);
                            int hexY = _freeStrikeUnit.UnitHexSprite.HexY;
                            int unitHexY = Unit.UnitHexSprite.HexY;
                            int hexX = _freeStrikeUnit.UnitHexSprite.HexX;
                            int unitHexX = Unit.UnitHexSprite.HexX;
                            int meleeDirectionIndex = TacticalTables.GetMeleeDirectionIndex(_freeStrikeUnit.UnitHexSprite.HexX, hexX - unitHexX, hexY - unitHexY);
                            _freeStrikeUnit.UnitHexSprite.SetDirection(meleeDirectionIndex.TruncateToByte());
                            Step = TokenStep.InitializeStrike;
                        }
                        catch (Exception exception)
                        {
                            Fail(exception, stage: "Start");
                        }

                        break;
                    case TokenStep.InitializeStrike:
                        try
                        {
                            if (_freeStrikeUnit.UnitHexSprite.ActionDone)
                            {
                                RandSeed = GetEngine().StrategicMap.Random(16777215);
                                if (StrikeOrNull is not null)
                                {
                                    ReleaseStrike(failureEnd: false);
                                }

                                strikeReleased = false;
                                Strike = CombatObject.CreateStrikeCombatAction(_freeStrikeUnit, target: Unit, defensive: true);
                                if (Strike.Damage == 0)
                                {
                                    _freeStrikeUnit.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.MeleeMiss);
                                }
                                else
                                {
                                    _freeStrikeUnit.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.MeleeHit);
                                }

                                Unit.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.Busy);
                                Step = TokenStep.ExecuteStrike;
                            }
                        }
                        catch (Exception exception)
                        {
                            Fail(exception, stage: "InitStrike");
                        }

                        break;
                    case TokenStep.ExecuteStrike:
                        try
                        {
                            if (_freeStrikeUnit.UnitHexSprite.ActionDone)
                            {
                                if (Strike.Damage > 0)
                                {
                                    Unit.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.Hit);
                                    TacticalBattleUnit.MakeHitBlood(Unit, Strike.Damage);
                                }

                                int hexY = Unit.UnitHexSprite.HexY;
                                HexGeometry.HexToPixel(Unit.UnitHexSprite.HexX, hexY, out int x, out int y);
                                if ((Strike.DamageTypes & ~Strike.Effects) != DamageTypes.None || Strike.Effects != DamageTypes.None)
                                {
                                    GameEngine engine = FindEngine() ?? throw new InvalidOperationException("A combat move token has no engine.");
                                    if ((Strike.DamageTypes & ~Strike.Effects) != DamageTypes.None)
                                    {
                                        CombatEvents.MakeDamageEffectHexSpriteList(x, y, damageTypes: Strike.DamageTypes & ~Strike.Effects, isResisted: false, engine: engine);
                                    }

                                    if (Strike.Effects != DamageTypes.None)
                                    {
                                        CombatEvents.MakeDamageEffectHexSpriteList(x, y, damageTypes: Strike.Effects, isResisted: true, engine: engine);
                                    }
                                }

                                Step = TokenStep.EndStrike;
                            }
                        }
                        catch (Exception exception)
                        {
                            Fail(exception, stage: "ExeStrike");
                        }

                        break;
                    case TokenStep.EndStrike:
                        try
                        {
                            if (Unit.UnitHexSprite.ActionDone || Strike.Damage == 0)
                            {
                                if (Strike.Damage > 0)
                                {
                                    GetEngine().CombatMap.Combat.ExecuteCombatAction(Strike);
                                }

                                Step = TokenStep.End;
                                _freeStrikeUnit.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.StepBack);
                            }
                        }
                        catch (Exception exception)
                        {
                            Fail(exception, stage: "EndStrike");
                        }

                        break;
                    case TokenStep.End:
                        try
                        {
                            if (_freeStrikeUnit.UnitHexSprite.ActionDone)
                            {
                                if (!Unit.GetEnabled())
                                {
                                    result = MoveStatus.Done;
                                }
                                else
                                {
                                    if (Unit.GetLocked())
                                    {
                                        Unit.UnitHexSprite.CancelMove();
                                        result = MoveStatus.Done;
                                    }
                                    else
                                    {
                                        Unit.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.Move);
                                    }
                                }

                                ReleaseStrike(failureEnd: false);

                                _freeStrikeUnit.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.Move);
                                Step = TokenStep.Start;
                                _freeStrikeUnit = null;
                                CheckFreeStrike();
                            }
                        }
                        catch (Exception exception)
                        {
                            Fail(exception, stage: "End");
                        }

                        break;
                    case TokenStep.FirstStrike:
                    case TokenStep.ExecuteEndStrike:
                    case TokenStep.StepUp:
                    case TokenStep.DelayStrike:
                    default:
                        break;
                }
            }
            else
            {
                if (Unit.GetEnabled())
                {
                    if (Unit.UnitHexSprite.Moving())
                    {
                        if (Unit.UnitHexSprite.MoveNext() == 100 || !Unit.UnitHexSprite.Visible)
                        {
                            result = ExecuteDefaultMove();
                            if (result == MoveStatus.Moving)
                            {
                                CheckFreeStrike();
                            }
                        }
                        else
                        {
                            result = MoveStatus.Moving;
                        }
                    }
                    else
                    {
                        if (MoveIndex != 0)
                        {
                            CombatMap combatMap = GetEngine().CombatMap;
                            bool isExplored = !combatMap.ExplorationEnabled;
                            if (!isExplored)
                            {
                                int hexY = Unit.UnitHexSprite.HexY;
                                int hexX = Unit.UnitHexSprite.HexX;
                                isExplored = combatMap.MapContainer.GetField(hexX, hexY, 0).GetExplored(combatMap.SeatedPlayer);
                            }

                            if (isExplored)
                            {
                                int hexY = Unit.UnitHexSprite.HexY;
                                int hexX = Unit.UnitHexSprite.HexX;
                                combatMap.MakeVisible(hexX, hexY, 0, radius: 3);
                            }

                            int direction = GetDirection(MoveIndex);
                            mapField = GetMapField(Path[MoveIndex - 1].Location);
                            if (mapField.GetPlayer() is null)
                            {
                                if (direction != 0)
                                {
                                    result = Unit.UnitHexSprite.MoveFirst(direction, instant: false) == -1 ? MoveStatus.Failed : MoveStatus.Moving;

                                    if (result == MoveStatus.Moving)
                                    {
                                        CheckFreeStrike();
                                    }
                                }
                                else
                                {
                                    result = ExecuteDefaultMove();
                                }
                            }
                            else
                            {
                                result = MoveStatus.Done;
                            }
                        }
                        else
                        {
                            result = MoveStatus.Done;
                        }
                    }
                }
            }

            if (result == MoveStatus.Done && !reported)
            {
                FinishDone(failureEnd: false);
            }
        }
        catch (Exception exception)
        {
            Fail(exception, stage: "");
        }

        return result;

        // A step flag is set before the body. The normal end lets a throw leave. The failure end
        // logs that throw at debug and runs the later steps.
        void RunStep(bool failureEnd, ref bool isDone, Action body)
        {
            if (isDone)
            {
                return;
            }

            isDone = true;
            if (!failureEnd)
            {
                body();
                return;
            }

            try
            {
                body();
            }
            catch (Exception cleanupError)
            {
                HostLog.CaughtFailureAgain(RtlHost.Logger, error: cleanupError, text: "Error during Token");
            }
        }

        void ReleaseStrike(bool failureEnd)
        {
            RunStep(failureEnd, isDone: ref strikeReleased, body: () =>
            {
                StrikeCombatAction? held = StrikeOrNull;
                Strike = null;
                if (held is not null)
                {
                    _ = held.Release();
                }
            });
        }

        void FinishDone(bool failureEnd)
        {
            RunStep(failureEnd, isDone: ref selectionCleared, body: () =>
            {
                if (TacticalArithmetic.ReadEnabled(Unit, failureEnd) && Unit.CombatPlayer == GetEngine().CombatMap.CurrentCombatPlayer)
                {
                    int hexX = Unit.UnitHexSprite.HexX;
                    CombatMap engineCombatMap = GetEngine().CombatMap;
                    engineCombatMap.Players.GetPlayers(engineCombatMap.CurrentCombatPlayer).LastX = hexX;
                    int hexY = Unit.UnitHexSprite.HexY;
                    engineCombatMap.Players.GetPlayers(engineCombatMap.CurrentCombatPlayer).LastY = hexY;
                }
            });
        }

        void Fail(Exception exception, string stage)
        {
            string DialogText() => stage.Length == 0 ? "Error during Token" : "Error during Token " + stage;
            string Caption() => "Error - TCMoveToken";
            if (exception is TacticalArithmeticOverflowException)
            {
                _ = TacticalArithmetic.EndTokenOnFailure(exception, dialogText: DialogText, caption: Caption, reported: ref reported);
                return;
            }

            result = MoveStatus.Done;
            bool isFirst = !reported;
            _ = TacticalArithmetic.EndTokenOnFailure(exception, dialogText: DialogText, caption: Caption, reported: ref reported);
            if (!isFirst)
            {
                return;
            }

            RunStep(failureEnd: true, isDone: ref activationSpent, body: () => Unit?.MovePoints = 0);
            RunStep(failureEnd: true, isDone: ref moveCancelled, body: () => Unit?.UnitHexSpriteOrNull?.CancelMove());
            ReleaseStrike(failureEnd: true);
            FinishDone(failureEnd: true);
        }
    }

    // CombatTE.pas:220
    public virtual bool Setup(TacticalBattleUnit unitObject, MovePath path)
    {
        Path.Clear();
        int startIndex = path.MovePointsToPosition(unitObject.MovePoints);
        if (startIndex != path.Count - 1)
        {
            for (int i = startIndex, last = path.Count - 1; i <= last; i++)
            {
                PathStep pathLocal = path[i];
                _ = Path.Add(pathLocal);
            }

            return true;
        }
        else
        {
            return false;
        }
    }

    // CombatTE.pas:253
    public MoveStatus ExecuteDefaultMove()
    {
        _ = Move();
        MapField? oldField = Unit.UnitHexSprite.Owner;
        MapField newField = GetMapField(Path[MoveIndex].Location);
        _ = Unit.UnitHexSprite.MoveTo(newField, moveCost: 0);
        MoveStatus result;
        if (newField.FindChildIndex(Unit.UnitHexSprite) != -1)
        {
            result = ProcessMove();
            PathStep path = Path[MoveIndex];
            Unit.MovedTo(oldField, newField, path.MoveCost);
            Rect oldFieldRectangle = new(oldField.HexX, oldField.HexY, oldField.HexX + 1, oldField.HexY + 1);
            GetEngine().CombatMap.TriggerMapChangedEvent(oldFieldRectangle, L: 0);
            if (MoveIndex == 0 && newField.FindChild(World.FleeLocation.ClassId) is not null && World.FleeLocation.IsExitOf(Unit))
            {
                Unit.SetStatus(CombatObjectStatuses.Fled);
                int hexY = Unit.UnitHexSprite.HexY;
                int hexX = Unit.UnitHexSprite.HexX;
                int unitHexY = Unit.UnitHexSprite.HexY;
                Rect unitRectangle = new(Unit.UnitHexSprite.HexX, unitHexY, hexX + 1, hexY + 1);
                GetEngine().CombatMap.UnitSelection.RemoveMoveObject(Unit.UnitHexSprite);
                try
                {
                    Unit.UnitHexSpriteOrNull?.Dispose();
                    GetEngine().CombatMap.TriggerMapChangedEvent(unitRectangle, L: 0);
                }
                finally
                {
                    Unit.UnitHexSprite = null;
                }

                return MoveStatus.Done;
            }
            else
            {
                CombatMap combatMap = GetEngine().CombatMap;
                if (combatMap.ExplorationEnabled)
                {
                    sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(Unit.GetPlayer());
                    int visibilityRange = Unit.GetVisibilityRange();
                    int hexY = Unit.UnitHexSprite.HexY;
                    int hexX = Unit.UnitHexSprite.HexX;
                    _ = combatMap.ExploreArea(hexX, hexY, 0, player: PlayerId.FromOriginal(playerNumber), range: visibilityRange);
                    int unitVisibilityRange = Unit.GetVisibilityRange();
                    int unitHexY = Unit.UnitHexSprite.HexY;
                    int unitHexX = Unit.UnitHexSprite.HexX;
                    GetEngine().CombatMap.MapChangedRadius(unitHexX, unitHexY, L: 0, radius: unitVisibilityRange + 1);
                }
                else
                {
                    int hexY = Unit.UnitHexSprite.HexY;
                    int hexX = Unit.UnitHexSprite.HexX;
                    int unitHexY = Unit.UnitHexSprite.HexY;
                    Rect unitRectangle = new(Unit.UnitHexSprite.HexX, unitHexY, hexX + 1, hexY + 1);
                    GetEngine().CombatMap.TriggerMapChangedEvent(unitRectangle, L: 0);
                }

                sbyte unitPlayerNumber = (sbyte)PlayerIdExtensions.ToOriginal(Unit.GetPlayer());
                if (GetEngine().StrategicMap.Players.GetPlayers(unitPlayerNumber).PlayerType != PlayerType.Human || GetEngine().CombatMap.Players.GetPlayers(Unit.CombatPlayer).Auto)
                {
                    Unit.MovePoints = 0;
                }
            }
        }
        else
        {
            Unit.UnitHexSprite = null;
            return MoveStatus.Done;
        }

        return result;
    }

    public enum TokenStep : byte
    {
        Start = 0, End = 1, FirstStrike = 2, InitializeStrike = 3, ExecuteStrike = 4, EndStrike = 5, ExecuteEndStrike = 6, StepUp = 7, DelayStrike = 8
    }
}
