// Translated from CombatTE.pas.
using System.Globalization;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Combat;
using Aow.Game.Combat.Actions;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Terrain;
using Aow.Rtl;

namespace Aow.Game.Commands;

public class CombatAbilityTouchMoveTokenEvent(CustomNode? owner) : CombatMoveTokenEvent(owner)
{

    // CombatTE.pas:624
    public new const int ClassId = 2_236_418;

    private BattleEffectSprite? _effect;

    public AbilityId? AbilityId { get; set; } = default(AbilityId);

    private BattleEffectType _effectType;
    private bool _successful;

    private CityWall? _wall;

    // CombatTE.pas:627
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        AbilityId = persister.OptionalId("AbilityId", value: AbilityId, width: IdWidth.Int32, fallback: 0);
    }

    // CombatTE.pas:633
    public override MoveStatus LastMove()
    {
        MoveStatus result = MoveStatus.Moving;
        bool reported = false;
        CombatAction? touchAction = null;
        bool touchReleased = false;
        bool strikeReleased = false;
        bool activationSpent = false;
        bool selectionCleared = false;
        try
        {
            int i;
            int x = default;
            TacticalBattleUnitHexSprite? hexSprite;
            switch (Step)
            {
                case TokenStep.Start:
                    try
                    {
                        _effectType = TacticalTables.AbilityTypes[AbilityIdExtensions.ToOriginal(AbilityId)];
                        Unit.UnitHexSprite.CancelMove();
                        Unit.UnitHexSprite.Unselect();
                        Unit.UnitHexSprite.SelectedAbility = AbilityIdExtensions.ToOriginal(AbilityId);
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
                            combatMap.MakeVisible(hexX, hexY, 0, radius: 5);
                        }

                        int unitHexY = Unit.UnitHexSprite.HexY;
                        PathStep pathY = Path[0];
                        int unitHexX = Unit.UnitHexSprite.HexX;
                        PathStep pathX = Path[0];
                        int meleeDirectionIndex = TacticalTables.GetMeleeDirectionIndex(Unit.UnitHexSprite.HexX, unitHexX - pathX.Location.X, unitHexY - pathY.Location.Y);
                        Unit.UnitHexSprite.SetDirection(meleeDirectionIndex.TruncateToByte());
                        if (AbilityId == Magic.Abilities.AbilityId.SelfDestruct)
                        {
                            Step = TokenStep.InitializeStrike;
                        }
                        else
                        {
                            if (AbilityId == Magic.Abilities.AbilityId.RoundAttack)
                            {
                                Step = TokenStep.ExecuteStrike;
                                Unit.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.RoundAttack);
                            }
                            else
                            {
                                Unit.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.StepUp);
                                PathStep path = Path[0];
                                PathStep path2 = Path[0];
                                CombatMap engineCombatMap = GetEngine().CombatMap;
                                hexSprite = engineCombatMap.MapContainer.MapLevels[0].GetField(path2.Location.X, path.Location.Y).FindOwnedChild<TacticalBattleUnitHexSprite>(TacticalBattleUnitHexSprite.ClassId);
                                PreviousUnit = hexSprite?.Unit;

                                if (PreviousUnitOrNull is not null && AbilityId != Magic.Abilities.AbilityId.WallCrushing)
                                {
                                    PreviousUnit.UnitHexSprite.SetDirection((Unit.UnitHexSprite.Direction + 3).TruncateToByte());
                                    if (PreviousUnit.UnitHexSprite.Direction > 6)
                                    {
                                        PreviousUnit.UnitHexSprite.SetDirection((PreviousUnit.UnitHexSprite.Direction - 6).TruncateToByte());
                                    }
                                }
                                else
                                {
                                    if (AbilityId == Magic.Abilities.AbilityId.WallCrushing)
                                    {
                                        PathStep path3 = Path[0];
                                        PathStep path4 = Path[0];
                                        _wall = engineCombatMap.MapContainer.MapLevels[0].GetField(path4.Location.X, path3.Location.Y).FindOwnedChild<CityWall>(CityWall.ClassId);
                                        if (_wall is null)
                                        {
                                            PathStep path5 = Path[0];
                                            PathStep path6 = Path[0];
                                            _wall = engineCombatMap.MapContainer.MapLevels[0].GetField(path6.Location.X, path5.Location.Y).FindOwnedChild(2_229_510) as CityWall;
                                        }

                                        if (_wall is null && AbilityId == Magic.Abilities.AbilityId.WallCrushing)
                                        {
                                            result = MoveStatus.Done;
                                        }
                                    }
                                    else
                                    {
                                        result = MoveStatus.Done;
                                    }
                                }

                                Step = TokenStep.StepUp;
                            }
                        }
                    }
                    catch (Exception exception)
                    {
                        Fail(exception, stage: "Start");
                    }

                    break;
                case TokenStep.StepUp:
                    try
                    {
                        if (Unit.UnitHexSprite.ActionDone)
                        {
                            Unit.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.Ability);
                            Step = TokenStep.InitializeStrike;
                        }
                    }
                    catch (Exception exception)
                    {
                        Fail(exception, stage: "StepUp");
                    }

                    break;
                case TokenStep.InitializeStrike:
                    try
                    {
                        Point3D point;
                        if (PreviousUnitOrNull is not null)
                        {
                            if (Unit.UnitHexSprite.ActionDone)
                            {
                                _effect = GetEngine().CombatMap.AddEffect(_effectType);
                                _effect.AbilityIndex = Magic.Abilities.AbilityId.FromInt32(AbilityIdExtensions.ToOriginal(AbilityId));
                                point = new Point3D();
                                int hexY = PreviousUnit.UnitHexSprite.HexY;
                                int pointX = point.X;
                                int pointY = point.Y;
                                HexGeometry.HexToPixel(PreviousUnit.UnitHexSprite.HexX, hexY, out pointX, out pointY);
                                point.X = pointX;
                                point.Y = pointY;
                                point.X += 16;
                                _effect.Path.Add(point);
                                Step = TokenStep.ExecuteStrike;
                            }
                        }
                        else
                        {
                            if (_wall is not null || AbilityId == Magic.Abilities.AbilityId.SelfDestruct)
                            {
                                switch (AbilityIdExtensions.ToOriginal(AbilityId))
                                {
                                    case Magic.Abilities.AbilityId.Values.WallCrushing:
                                        Step = TokenStep.End;
                                        GetEngine().Random.Seed = GetEngine().StrategicMap.Random(16777215);
                                        // This ability is not the self destruction, so the test above found the wall.
                                        int defense = _wall!.GetDefense();
                                        int executeDamageRole = AbilityRules.ExecuteDamageRole(TacticalTables.TacticalBattleDamage[0], attackDefense: TacticalTables.TacticalBattleAttack[0] - defense, engine: GetEngine());
                                        _wall.SetHitPoints(_wall.HitPoints - executeDamageRole);
                                        Unit.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.StepBack);
                                        break;
                                    case Magic.Abilities.AbilityId.Values.SelfDestruct:
                                        _effect = GetEngine().CombatMap.AddEffect(_effectType);
                                        _effect.AbilityIndex = Magic.Abilities.AbilityId.FromInt32(AbilityIdExtensions.ToOriginal(AbilityId));
                                        point = new Point3D();
                                        PathStep path = Path[1];
                                        int pointX = point.X;
                                        int pointY = point.Y;
                                        HexGeometry.HexToPixel(Path[1].Location.X, path.Location.Y, out pointX, out pointY);
                                        point.X = pointX;
                                        point.Y = pointY;
                                        point.X += 16;
                                        _effect.Path.Add(point);
                                        Step = TokenStep.ExecuteStrike;
                                        break;
                                    default:
                                        break;
                                }
                            }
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
                        int y = default;
                        if (_effect is null)
                        {
                            if (!Unit.GetEnabled())
                            {
                                result = MoveStatus.Done;
                            }
                            else
                            {
                                switch (AbilityIdExtensions.ToOriginal(AbilityId))
                                {
                                    case Magic.Abilities.AbilityId.Values.RoundAttack:
                                        if (Unit.UnitHexSprite.ActionDone || Unit.UnitHexSprite.ActionFrame >= 17)
                                        {
                                            result = MoveStatus.Done;
                                        }
                                        else
                                        {
                                            if (TacticalTables.RangedAttackDirection[Unit.UnitHexSprite.ActionFrame] > 0)
                                            {
                                                i = ((TacticalTables.RangedAttackDirection[Unit.UnitHexSprite.ActionFrame] + Unit.UnitHexSprite.Direction) % 6) + 1;
                                                PathStep path = Path[1];
                                                HexGeometry.CenterHexNumberToHex(Path[1].Location.X, path.Location.Y, hexNumber: i, ref x, ref y);
                                                hexSprite = GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(x, y).FindOwnedChild<TacticalBattleUnitHexSprite>(TacticalBattleUnitHexSprite.ClassId);
                                                if (hexSprite is null || hexSprite == Unit.UnitHexSprite)
                                                {
                                                    PreviousUnit = null;
                                                }
                                                else
                                                {
                                                    if (hexSprite.Unit.GetAbilityEnabled(Magic.Abilities.AbilityId.Flying))
                                                    {
                                                        PreviousUnit = null;
                                                    }
                                                    else
                                                    {
                                                        GetEngine().Random.Seed = GetEngine().StrategicMap.Random(16777215);
                                                        strikeReleased = false;
                                                        Strike = CombatObject.CreateStrikeCombatAction(Unit, target: hexSprite.Unit, defensive: true);
                                                        if (Strike.Damage > 0)
                                                        {
                                                            hexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.Hit);
                                                            Unit.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.RoundAttackHit);
                                                            TacticalBattleUnit.MakeHitBlood(hexSprite.Unit, Strike.Damage);
                                                            GetEngine().CombatMap.Combat.ExecuteCombatAction(Strike);
                                                        }
                                                        else
                                                        {
                                                            Unit.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.RoundAttack);
                                                        }

                                                        ReleaseStrike(failureEnd: false);
                                                    }
                                                }
                                            }
                                        }

                                        break;
                                    default:
                                        break;
                                }
                            }
                        }
                        else
                        {
                            if (_effect.Done)
                            {
                                if (!Unit.GetEnabled())
                                {
                                    result = MoveStatus.Done;
                                }
                                else
                                {
                                    // GetAbility asserts on a negative id. The touch switch did nothing for one, so a negative id stays off that lookup.
                                    touchAction = AbilityId is { } abilityId && abilityId.Value >= 0
                                        ? GetEngine().GamePack.AbilityControl.FindAbility(abilityId)?.CreateTouchMoveCombatAction(Unit, target: PreviousUnit)
                                        : null;
                                    if (touchAction is not null)
                                    {
                                        CombatAction created = touchAction;
                                        _successful = created.TouchSucceeded;
                                        GetEngine().CombatMap.Combat.ExecuteCombatAction(created);
                                        ReleaseTouch(failureEnd: false);
                                        if (created is PossessCombatAction)
                                        {
                                            int unitGraphicsResourceIndex = Unit.Troop.UnitGraphicsResourceIndex;
                                            Unit.UnitHexSprite.SetUnitGraphicsResourceIndex(unitGraphicsResourceIndex);
                                            if (!PreviousUnit.GetEnabled())
                                            {
                                                _ = Unit.UnitHexSprite.MoveTo(PreviousUnit.UnitHexSprite.Owner, moveCost: 0);
                                                Unit.UnitHexSprite.SetDirection(PreviousUnit.UnitHexSprite.Direction);
                                                Unit.UnitHexSprite.OffsetX = 0;
                                                Unit.UnitHexSprite.OffsetY = 0;
                                                GetEngine().CombatMap.UnitSelection.RemoveMoveObject(PreviousUnit.UnitHexSprite);
                                                try
                                                {
                                                    PreviousUnit.UnitHexSpriteOrNull?.Dispose();
                                                }
                                                finally
                                                {
                                                    PreviousUnit.UnitHexSprite = null;
                                                }

                                                result = MoveStatus.Done;
                                            }
                                        }
                                    }
                                }

                                if (!Unit.GetEnabled() || ((AbilityId == Magic.Abilities.AbilityId.Possess || AbilityId == Magic.Abilities.AbilityId.Possessed) && _successful))
                                {
                                    result = MoveStatus.Done;
                                }
                                else
                                {
                                    if (!_successful && PreviousUnitOrNull is not null && PreviousUnit.GetEnabled() && !PreviousUnit.GetLocked() && CombatObject.MeleeDamageTypes(PreviousUnit) != DamageTypes.None && PreviousUnit.Side != Unit.Side)
                                    {
                                        GetEngine().Random.Seed = GetEngine().StrategicMap.Random(16777215);
                                        strikeReleased = false;
                                        Strike = CombatObject.CreateStrikeCombatAction(PreviousUnit, target: Unit, defensive: true);
                                        if (Strike.Damage == 0)
                                        {
                                            PreviousUnit.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.MeleeMiss);
                                        }
                                        else
                                        {
                                            PreviousUnit.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.MeleeHit);
                                        }

                                        Unit.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.Busy);
                                        Step = TokenStep.EndStrike;
                                    }
                                    else
                                    {
                                        Step = TokenStep.End;
                                        Unit.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.StepBack);
                                    }
                                }
                            }
                            else
                            {
                                if (Unit.GetEnabled())
                                {
                                    switch (AbilityIdExtensions.ToOriginal(AbilityId))
                                    {
                                        case Magic.Abilities.AbilityId.Values.SelfDestruct:
                                            if (_effect.Frame == 5)
                                            {
                                                Ability strikeAbility = GetEngine().GamePack.AbilityControl[Magic.Abilities.AbilityId.SelfDestruct];
                                                CombatStrike strike = new(Unit);
                                                i = 0;
                                                for (; i <= 6; i += 1)
                                                {
                                                    PathStep path = Path[1];
                                                    HexGeometry.CenterHexNumberToHex(Path[1].Location.X, path.Location.Y, hexNumber: i, ref x, ref y);
                                                    GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(x, y).Visit<ICombatStrikeTarget>((target, visit) => target.TakeAbilityStrike(strikeAbility, strike: strike, visit: visit));
                                                    EffectPaths.CreateFire(50, x, y, engine: GetEngine());
                                                }

                                                Unit.DeathMethod = TacticalBattleUnitDeathMethod.Explode;
                                            }

                                            break;
                                        default:
                                            break;
                                    }
                                }
                            }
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
                        if (PreviousUnit.UnitHexSprite.ActionDone)
                        {
                            if (Strike.Damage > 0)
                            {
                                Unit.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.Hit);
                                TacticalBattleUnit.MakeHitBlood(Unit, Strike.Damage);
                            }

                            int hexY = Unit.UnitHexSprite.HexY;
                            HexGeometry.HexToPixel(Unit.UnitHexSprite.HexX, hexY, out i, out x);
                            if ((Strike.DamageTypes & ~Strike.Effects) != DamageTypes.None)
                            {
                                CombatEvents.MakeDamageEffectHexSpriteList(i + Unit.UnitHexSprite.OffsetX, x + Unit.UnitHexSprite.OffsetY, damageTypes: Strike.DamageTypes & ~Strike.Effects, isResisted: false, engine: GetEngine());
                            }

                            if (Strike.Effects != DamageTypes.None)
                            {
                                CombatEvents.MakeDamageEffectHexSpriteList(i + Unit.UnitHexSprite.OffsetX, x + Unit.UnitHexSprite.OffsetY, damageTypes: Strike.Effects, isResisted: true, engine: GetEngine());
                            }

                            Step = TokenStep.ExecuteEndStrike;
                        }
                    }
                    catch (Exception exception)
                    {
                        Fail(exception, stage: "StrikeBack");
                    }

                    break;
                case TokenStep.ExecuteEndStrike:
                    try
                    {
                        if (Unit.UnitHexSprite.ActionDone || Strike.Damage == 0)
                        {
                            if (Strike.Damage > 0)
                            {
                                GetEngine().CombatMap.Combat.ExecuteCombatAction(Strike);
                            }

                            if (Unit.GetEnabled())
                            {
                                Step = TokenStep.End;
                                Unit.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.StepBack);
                            }
                            else
                            {
                                result = MoveStatus.Done;
                            }
                        }
                    }
                    catch (Exception exception)
                    {
                        Fail(exception, stage: "ExeStrikeBack");
                    }

                    break;
                case TokenStep.End:
                    if (Unit.UnitHexSprite.ActionDone)
                    {
                        result = MoveStatus.Done;
                    }

                    break;
                case TokenStep.FirstStrike:
                case TokenStep.DelayStrike:
                default:
                    break;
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

        void ReleaseTouch(bool failureEnd)
        {
            RunStep(failureEnd, isDone: ref touchReleased, body: () =>
            {
                CombatAction? held = touchAction;
                touchAction = null;
                if (held is not null)
                {
                    _ = held.Release();
                }
            });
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
            ReleaseStrike(failureEnd);
            RunStep(failureEnd, isDone: ref selectionCleared, body: () =>
            {
                if (TacticalArithmetic.ReadEnabled(Unit, failureEnd))
                {
                    Unit.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.Move);
                    Unit.UnitHexSprite.SelectedAbility = -1;
                    Unit.MovePoints = 0;
                    Unit.UnitHexSprite.Unselect();
                    CombatMap getPlayersCombatMap = GetEngine().CombatMap;
                    if (Unit.CombatPlayer == getPlayersCombatMap.CurrentCombatPlayer)
                    {
                        int hexX = Unit.UnitHexSprite.HexX;
                        getPlayersCombatMap.Players.GetPlayers(getPlayersCombatMap.CurrentCombatPlayer).LastX = hexX;
                        int hexY = Unit.UnitHexSprite.HexY;
                        getPlayersCombatMap.Players.GetPlayers(getPlayersCombatMap.CurrentCombatPlayer).LastY = hexY;
                    }
                }
            });
        }

        void Fail(Exception exception, string stage)
        {
            string DialogText() => stage.Length == 0 ? "Error during Token" : "Error during Token " + stage;
            string Caption() => "Error - TCTouchToken " + AbilityIdExtensions.ToOriginal(AbilityId).ToString(CultureInfo.InvariantCulture);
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
            ReleaseTouch(failureEnd: true);
            FinishDone(failureEnd: true);
        }
    }
}
