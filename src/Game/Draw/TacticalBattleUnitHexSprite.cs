// Translated from AoWTC.pas.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Combat.Actions;
using Aow.Game.Commands;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;
using static Aow.Rtl.DelphiAssert;
using static Aow.Rtl.DelphiRandom;
using static Aow.Rtl.IntegerObjects;

namespace Aow.Game.Draw;

// Unit. MoveIndicator. IndicatorStep. Action. ActionDone. ActionFrame. OffsetX.
// OffsetY. SelectedAbility. SelectedSpell. CombatAbilityCount. Abilities. Busy
public partial class TacticalBattleUnitHexSprite(CustomNode? owner) : UnitHexSprite(owner), IFieldOwner, IScannerIconSource, ICombatStrikeTarget
{

    // AoWTC.pas:3348
    public new const int ClassId = 2_228_484;

    // Initialize sets it. A sprite that has no unit yet asks UnitOrNull.
    [AllowNull]
    public TacticalBattleUnit Unit { get; set; }

    public TacticalBattleUnit? UnitOrNull => Unit;

    private int _moveIndicator;
    private int _indicatorStep;

    public SpriteAction Action { get; private set; }
    public bool ActionDone { get; private set; }
    public int ActionFrame { get; private set; }

    public int OffsetX { get; internal set; }
    public int OffsetY { get; internal set; }

    public int SelectedAbility { get; set; }
    public int SelectedSpell { get; set; }
    public int CombatAbilityCount { get; private set; }
    // Activate makes it.
    public List<CombatAbilityRef> Abilities { get; private set; } = null!;
    public bool Busy { get; set; }

    // AoWTC.pas:3566
    protected internal override void ForEachForward(EngineNotice notice, Action<EngineObject> visit, Action runAfterChildren)
    {
        base.ForEachForward(notice, visit: visit, runAfterChildren: runAfterChildren);
        if (notice != IMapRelease.ReleaseMapNotice && UnitOrNull is not null)
        {
            visit(Unit);
        }
    }

    // AoWTC.pas:3461
    public virtual void TakeAbilityStrike(Ability ability, CombatStrike strike, MapFieldVisit visit)
    {
        if (visit.HexNumber == 0 && ability.StrikeReach.HasFlag(StrikeTargets.Units))
        {
            RandSeed = GetEngine().StrategicMap.Random(16_777_215);
            DamageCombatAction? damageAction = ability.CreateStrikeCombatAction(strike.Attacker, target: Unit);
            if (damageAction is not null)
            {
                RefCountedInitialization.HandOffAndRelease(damageAction, handOff: () =>
                {
                    if (damageAction.Damage > 0)
                    {
                        SetAction(SpriteAction.Hit);
                    }
                    GetEngine().CombatMap.Combat.ExecuteCombatAction(damageAction);
                });
            }
        }
    }

    // AoWTC.pas:3461
    public virtual void TakeSpellStrike(Spell spell, CombatStrike strike, MapFieldVisit visit)
    {
        if (visit.HexNumber == 0
            && (spell.StrikeReach.HasFlag(StrikeTargets.Units)
                || (spell.StrikeReach.HasFlag(StrikeTargets.GroundUnits)
                    && !Unit.Troop.GetMoveTypes().Contains(MoveTypes.Flying)
                    && Owner.TerrainNumber != TerrainType.Water.ToOriginal()
                    && Owner.TerrainNumber != TerrainType.Lava.ToOriginal())))
        {
            RandSeed = GetEngine().StrategicMap.Random(16_777_215);
            DamageCombatAction spellDamage = spell.CreateCombatAction<DamageCombatAction>(strike.Attacker, target: Unit, chargeMana: false);
            RefCountedInitialization.HandOffAndRelease(spellDamage, handOff: () =>
            {
                if (spellDamage.Damage > 0)
                {
                    SetAction(SpriteAction.Hit);
                }
                GetEngine().CombatMap.Combat.ExecuteCombatAction(spellDamage);
            });
        }
    }

    // AoWTC.pas:3461
    public virtual void Shake(int amplitude, MapFieldVisit visit)
    {
        if (visit.HexNumber == 0)
        {
            OffsetX = PresentationRandom.Draw((amplitude * 2) + 1) - amplitude;
            OffsetY = PresentationRandom.Draw((amplitude * 2) + 1) - amplitude;
        }
    }

    // AoWTC.pas:3461
    public virtual void StopShaking(MapFieldVisit visit)
    {
        if (visit.HexNumber == 0)
        {
            OffsetX = 0;
            OffsetY = 0;
        }
    }

    public virtual void AddScannerIcon(ScannerIconQuery query, MapFieldVisit visit)
    {
        GameEngine engine = GetEngine();
        if (visit.HexNumber == 0 && (!engine.CombatMap.FogEnabled || Owner.FogCount != 0))
        {
            if (Unit.GetPlayer() != PlayerId.Independent)
            {
                sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(Unit.GetPlayer());
                Player? unitPlayer = engine.StrategicMap.Players.GetPlayers(playerNumber);
                query.Value |= unitPlayer.PlayerRace + 1;
            }
            else
            {
                query.Value |= 0b1101;
            }
        }
    }

    public virtual PlayerId? GetFieldPlayer(MapFieldVisit visit)
        => visit.HexNumber == 0 ? Unit.GetPlayer().NormalizeOptional() : null;

    // AoWTC.pas:3370
    public override void CanMoveOn(in HexSpriteMoveOnInfo info, ref HexSpriteMoveOnResult moveResult)
    {
        int x = default;
        int y = default;
        MovementHexSprite? movement;
        AbilityCombatInfo abilityInfo = default;
        AbilityCombatInfo enemyInfo = default;
        GameEngine engine = GetEngine();
        if (info.HexNumber == 0)
        {
            moveResult.Code = -1;
            moveResult.Done = true;
            int hexY = HexY;
            int hexX = HexX;
            CombatMap combatMap = engine.CombatMap;
            movement = combatMap.MapContainer.MapLevels[0].Field[hexX, hexY].FindOwnedChild<MovementHexSprite>(MovementHexSprite.ClassId);
            if (movement is not null && movement.Enabled)
            {
                if (((CombatMoveControl)info.Sender).UnitHexSprite.Unit.Side == Unit.Side)
                {
                    moveResult.Code = 0;
                    moveResult.Done = false;
                    return;
                }
            }

            if (HexX != ((MoveControl)info.Sender).Destination.X && ((MoveControl)info.Sender).Destination.X != -1)
            {
                return;
            }

            if (HexY != ((MoveControl)info.Sender).Destination.Y && ((MoveControl)info.Sender).Destination.Y != -1)
            {
                return;
            }

            if (!((CombatMoveControl)info.Sender).MoveFlags.Contains(CombatMoveModes.Move) && !((CombatMoveControl)info.Sender).MoveFlags.Contains(CombatMoveModes.MoveRanged) && combatMap.UnitSelection.MoveSettingsList.GetCount() >= 2)
            {
                return;
            }

            if (((CombatMoveControl)info.Sender).UnitHexSprite.SelectedAbility <= -1 && (CombatObject.MeleeDamageTypes(((CombatMoveControl)info.Sender).UnitHexSprite.Unit) == DamageTypes.None || (Unit.GetAbilityEnabled(AbilityId.Flying) && !((CombatMoveControl)info.Sender).UnitHexSprite.Unit.GetAbilityEnabled(AbilityId.Flying))) && !((CombatMoveControl)info.Sender).MoveFlags.Contains(CombatMoveModes.MoveRanged) && !((CombatMoveControl)info.Sender).MoveFlags.Contains(CombatMoveModes.Move))
            {
                return;
            }

            if (((CombatMoveControl)info.Sender).UnitHexSprite.SelectedAbility == -1)
            {
                if (!((CombatMoveControl)info.Sender).MoveFlags.Contains(CombatMoveModes.Move) && !((CombatMoveControl)info.Sender).MoveFlags.Contains(CombatMoveModes.MoveRanged))
                {
                    if (Unit.Side == ((CombatMoveControl)info.Sender).UnitHexSprite.Unit.Side)
                    {
                        return;
                    }
                }

                moveResult.Code = 0;
                return;
            }

            engine.GamePack.AbilityControl[AbilityId.FromInt32(((CombatMoveControl)info.Sender).UnitHexSprite.SelectedAbility)].GetCombatInfo(((CombatMoveControl)info.Sender).UnitHexSprite.Unit.Troop, info: ref abilityInfo);
            if (abilityInfo.TargetTypes.Contains(CombatTargetTypes.Friend) && Unit.Side == ((CombatMoveControl)info.Sender).UnitHexSprite.Unit.Side)
            {
                goto Touch;
            }

            engine.GamePack.AbilityControl[AbilityId.FromInt32(((CombatMoveControl)info.Sender).UnitHexSprite.SelectedAbility)].GetCombatInfo(((CombatMoveControl)info.Sender).UnitHexSprite.Unit.Troop, info: ref enemyInfo);
            if (!enemyInfo.TargetTypes.Contains(CombatTargetTypes.Enemy))
            {
                return;
            }

            if (Unit.Side == ((CombatMoveControl)info.Sender).UnitHexSprite.Unit.Side)
            {
                return;
            }

        Touch:
            if (engine.GamePack.AbilityControl.GetAbility<TouchAbility>(AbilityId.FromInt32(((CombatMoveControl)info.Sender).UnitHexSprite.SelectedAbility)).CanTouch(((CombatMoveControl)info.Sender).UnitHexSprite.Unit, target: Unit))
            {
                moveResult.Code = 0;
            }
        }
        else
        {
            int hexY = HexY;
            HexGeometry.CenterHexNumberToHex(HexX, hexY, info.HexNumber, ref x, ref y);
            if (moveResult.Code < 30)
            {
                moveResult.Code = ((MoveControl)info.Sender).MovePointTable.CostOf(info.MapField.TerrainNumber, overlayIndex: info.MapField.OverlayType.ToOriginal() - MovementTables.FirstOverlay);
            }

            if (moveResult.Code <= -1)
            {
                return;
            }

            if (info.HexNumber >= 7)
            {
                return;
            }

            if (HexX == ((MoveControl)info.Sender).Destination.X && HexY == ((MoveControl)info.Sender).Destination.Y)
            {
                return;
            }

            if (Unit.Side == ((CombatMoveControl)info.Sender).UnitHexSprite.Unit.Side)
            {
                return;
            }

            if (CombatObject.MeleeDamageTypes(Unit) == DamageTypes.None)
            {
                return;
            }

            if (Unit.GetLocked())
            {
                return;
            }

            if (Unit.GetAbilityEnabled(AbilityId.Flying) != ((CombatMoveControl)info.Sender).UnitHexSprite.Unit.GetAbilityEnabled(AbilityId.Flying))
            {
                return;
            }

            if (((MoveControl)info.Sender).Destination.X >= 0 && ((MoveControl)info.Sender).Destination.Y >= 0 && HexGeometry.DeltaHexToRadius(x, y, ((MoveControl)info.Sender).Destination.X, ((MoveControl)info.Sender).Destination.Y) <= 1)
            {
                if (engine.CombatMap.MapContainer.MapLevels[0].Field[((MoveControl)info.Sender).Destination.X, ((MoveControl)info.Sender).Destination.Y].FindOwnedChild(ClassId) is not null)
                {
                    return;
                }
            }

            if (moveResult.Code > 96)
            {
                moveResult.Code = 127;
                return;
            }

            moveResult.Code += 30;
        }
    }

    // AoWTC.pas:3447
    public override void Activate()
    {
        base.Activate();
        SetUnitGraphicsResourceIndex(Unit.Troop.UnitGraphicsResourceIndex);
        Abilities = [];
        CreateTacticalBattleAbilityList();
        CombatMap combatMap = GetEngine().CombatMap;
        combatMap.FrameStarted += NewFrame;
        if (combatMap.ExplorationEnabled)
        {
            sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(Unit.GetPlayer());
            int visibilityRange = Unit.GetVisibilityRange();
            int hexY = HexY;
            int hexX = HexX;
            _ = combatMap.ExploreArea(hexX, hexY, 0, player: PlayerId.FromOriginal(playerNumber), range: visibilityRange);
        }

        ActionFrame = -1;
        SelectedAbility = -1;
        SelectedSpell = -1;
    }

    // AoWTC.pas:3339
    public override void Deactivate()
    {
        FindEngine()?.CombatMapOrNull?.FrameStarted -= NewFrame;

        for (int i = 0, last = Abilities.Count - 1; i <= last; i++)
        {
            (Abilities[i] as IDisposable)?.Dispose();
        }

        Abilities.Clear();
        base.Deactivate();
    }

    // AoWTC.pas:3439
    public override void UpdateMapField(in HexSpriteMapFieldInfo info)
    {
        if (info.HexNumber == 0)
        {
            info.MapField.FieldFlags = info.MapField.FieldFlags | MapField.MoveOnFlag | MapField.MoveOverFlag | MapField.OwnerFlag;
        }
        else
        {
            if (info.HexNumber <= 6)
            {
                info.MapField.FieldFlags = info.MapField.FieldFlags | MapField.MoveOnFlag;
            }
        }
    }

    // AoWTC.pas:3784
    public override void Select()
    {
        base.Select();
        CreateTacticalBattleAbilityList();
        SelectedAbility = -1;
        GameEngine engine = GetEngine();
        CombatMap combatMap = engine.CombatMap;
        if (combatMap.UnitSelection.TacticalBattleUnitHexSprite != this)
        {
            combatMap.UnitSelection.SetTacticalBattleUnitHexSprite(this);
        }

        _ = UnitGraphicsResource.SfxLibraries[0].Play(0);
        CombatMap engineCombatMap = engine.CombatMap;
        if (engineCombatMap.SeatedCombatPlayer == Unit.CombatPlayer)
        {
            engineCombatMap.Players.GetPlayers(engineCombatMap.SeatedCombatPlayer).LastUnit = Unit;
        }
    }

    // AoWTC.pas:3796
    public override void Unselect()
    {
        base.Unselect();
        if (FindEngine()?.CombatMapOrNull is { } combatMap)
        {
            if (combatMap.UnitSelection.TacticalBattleUnitHexSprite == this)
            {
                combatMap.UnitSelection.Unselect();
            }
        }
    }

    // AoWTC.pas:3357
    public override int GetMoveSteps()
    {
        int result;
        switch (GetEngine().Registry.GetMovementSpeed())
        {
            case GameSettings.MovementSpeed.Fast:
                result = base.GetMoveSteps();
                return result > 8 ? result - 4 : 4;
            case GameSettings.MovementSpeed.Turbo:
                return 2;
            case GameSettings.MovementSpeed.Normal:
            default:
                return base.GetMoveSteps();
        }
    }

    // AoWTC.pas:3351
    public void Initialize(TacticalBattleUnit unit)
    {
        Unit = unit;
        Unit.UnitHexSprite = this;
    }

    // AoWTC.pas:3804
    public bool MeleeMoveTacticalBattle(MovePath path)
    {
        sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(Unit.GetPlayer());
        if (GetEngine().StrategicMap.TokenManager.PlayerReady(PlayerId.FromOriginal(playerNumber)) && path.Count > 1)
        {
            TacticalBattleMeleeMoveTokenEvent? tokenEvent = CreateTacticalBattleMeleeMoveTokenEvent(Unit, path);
            if (tokenEvent is not null)
            {
                RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () =>
                {
                    sbyte tokenPlayerNumber = (sbyte)PlayerIdExtensions.ToOriginal(Unit.GetPlayer());
                    GetEngine().StrategicMap.TokenManager.GetTokenControl(PlayerId.FromOriginal(tokenPlayerNumber)).AddEvent(tokenEvent);
                });
                return true;
            }
        }

        return false;
    }

    // AoWTC.pas:3836
    public int SelectAbility(int abilityId)
    {
        GameEngine engine = GetEngine();
        CombatMap combatMap = engine.CombatMap;
        combatMap.UnitSelection.DeactivateRangedPath();
        SelectedAbility = -1;
        int result = -1;
        if (combatMap.CurrentCombatPlayer == combatMap.SeatedCombatPlayer)
        {
            int index = -1;
            for (int i = 0, last = Abilities.Count - 1; i <= last; i++)
            {
                if (Abilities[i].Ability.Value == abilityId)
                {
                    index = i;
                }
            }

            if (!Unit.GetLocked() && Unit.MovePoints > 0 && Unit.CombatPlayer == combatMap.CurrentCombatPlayer && index < CombatAbilityCount && index > -1)
            {
                if (abilityId == 52)
                {
                    if (Unit.Troop.Moves == Unit.MovePoints)
                    {
                        _ = engine.GamePack.AbilityControl[AbilityId.FromInt32(abilityId)].ActivateCombat(Unit.Troop, reason: out _);
                        SelectedSpell = -1;
                        SelectedAbility = abilityId;
                        result = index;
                    }
                }
                else
                {
                    GamePack gamePack = engine.GamePack;
                    CombatMode combatMode = gamePack.AbilityControl[AbilityId.FromInt32(abilityId)].GetCombatMode(Unit.Troop);
                    if (combatMode is >= CombatMode.ShortRange and <= CombatMode.LongRange)
                    {
                        if (Unit.Troop.Moves == Unit.MovePoints)
                        {
                            CombatMap engineCombatMap = engine.CombatMap;
                            engineCombatMap.UnitSelection.RangedPathHexSprite.Range = gamePack.AbilityControl[AbilityId.FromInt32(abilityId)].GetCombatMode(Unit.Troop) == CombatMode.ShortRange
                                ? 4
: gamePack.AbilityControl[AbilityId.FromInt32(abilityId)].GetCombatMode(Unit.Troop) == CombatMode.MediumRange
                                    ? 8
                                    : 12;

                            engineCombatMap.UnitSelection.RangedPathHexSprite.Selection = engineCombatMap.UnitSelection;
                            _ = engineCombatMap.DynamicFixedVisibleHexSprite.AddChild(engineCombatMap.UnitSelection.RangedPathHexSprite);
                            SelectedAbility = abilityId;
                            result = index;
                        }
                    }
                    else
                    {
                        SelectedAbility = abilityId;
                        result = index;
                    }
                }
            }
        }

        CombatMap getCountCombatMap = engine.CombatMap;
        for (int i = 0, last = getCountCombatMap.UnitSelection.MoveSettingsList.GetCount() - 1; i <= last; i++)
        {
            MoveSettings moveSettings = getCountCombatMap.UnitSelection.MoveSettingsList.GetMoveSettings(i);
            moveSettings.Path.Clear();
        }

        getCountCombatMap.UnitSelection.RangedPath.Clear();
        getCountCombatMap.UnitSelection.UpdateMoveCursor();
        engine.CombatMap.OnUnitChanged(this);
        return result;
    }

    // AoWTC.pas:3870
    public int SelectSpell(SpellId spellId)
    {
        SpellCombatInfo info = default;
        GameEngine engine = GetEngine();
        CombatMap combatMap = engine.CombatMap;
        combatMap.UnitSelection.DeactivateRangedPath();
        SelectedSpell = spellId.Value;
        engine.GamePack.SpellControl[spellId].GetCombatInfo(Unit.Troop, ref info);
        if (info.Range != 0)
        {
            combatMap.UnitSelection.RangedPathHexSprite.Range = info.Range == -1 ? 100 : info.Range.TruncateToUInt16();

            combatMap.UnitSelection.RangedPathHexSprite.Selection = combatMap.UnitSelection;
            _ = combatMap.DynamicFixedVisibleHexSprite.AddChild(combatMap.UnitSelection.RangedPathHexSprite);
        }

        int result = spellId.Value;
        for (int i = 0, last = combatMap.UnitSelection.MoveSettingsList.GetCount() - 1; i <= last; i++)
        {
            MoveSettings moveSettings = combatMap.UnitSelection.MoveSettingsList.GetMoveSettings(i);
            moveSettings.Path.Clear();
        }

        combatMap.UnitSelection.RangedPath.Clear();
        switch (TacticalTables.SpellTypes[spellId.Value])
        {
            case BattleEffectType.ScreenNESW:
            case BattleEffectType.SacredWrath:
            case BattleEffectType.Tremors:
            case BattleEffectType.HighPrayer:
            case BattleEffectType.ShockWave:
                _ = AbilityRangedTacticalBattle(0, 0);
                result = -1;
                Unselect();
                break;
            case BattleEffectType.None:
            case BattleEffectType.Arrow:
            case BattleEffectType.Rock:
            case BattleEffectType.Comet:
            case BattleEffectType.Touch:
            case BattleEffectType.Breath:
            case BattleEffectType.CometBall:
            case BattleEffectType.Effect:
            case BattleEffectType.FBExplosion:
            case BattleEffectType.ScreenNS:
            case BattleEffectType.Ray:
            case BattleEffectType.Chain:
            case BattleEffectType.Swarm:
            case BattleEffectType.ScreenSwarm:
            case BattleEffectType.SFOverlay:
            case BattleEffectType.DamLightning:
            case BattleEffectType.DamFire:
            case BattleEffectType.DamPoison:
            case BattleEffectType.DamMagic:
            case BattleEffectType.DamHoly:
            case BattleEffectType.DamDeath:
            case BattleEffectType.DamCold:
            case BattleEffectType.SWComet:
            case BattleEffectType.Dispel:
            case BattleEffectType.WallSmoke:
            case BattleEffectType.Blood:
            case BattleEffectType.AltArrow:
            case BattleEffectType.Geyser:
            case BattleEffectType.GeyserWater:
            case BattleEffectType.HailImpact:
            case BattleEffectType.Cloud:
            case BattleEffectType.CloudPuff:
            case BattleEffectType.HitGround:
            case BattleEffectType.HitWater:
            case BattleEffectType.PrayerGlow:
            case BattleEffectType.Resurrect:
            case BattleEffectType.FrostBeam:
            case BattleEffectType.Frost:
            case BattleEffectType.MindDecay:
            case BattleEffectType.DecayLeg:
            case BattleEffectType.DecayComet:
            case BattleEffectType.SacFlame:
            case BattleEffectType.Winds:
            case BattleEffectType.SacFire:
            case BattleEffectType.BreathDam:
            default:
                break;
        }

        engine.CombatMap.UnitSelection.UpdateMoveCursor();
        engine.CombatMap.OnUnitChanged(this);
        return result;
    }

    // AoWTC.pas:3895
    public void CreateTacticalBattleAbilityList()
    {
        for (int i = 0, last = Abilities.Count - 1; i <= last; i++)
        {
            (Abilities[i] as IDisposable)?.Dispose();
        }

        Abilities.Clear();
        CombatAbilityCount = 0;
        GamePack gamePack = GetEngine().GamePack;
        foreach (CatalogSlot<Ability?> abilityRow in CatalogSequence.Range(gamePack.AbilityControl.Abilities, first: 1, last: 169))
        {
            int slot = abilityRow.Slot;
            if (Unit.GetAbilityEnabled(AbilityId.FromInt32(slot)))
            {
                CombatAbilityRef ability = new()
                {
                    Ability = AbilityId.FromInt32(slot)
                };
                if (gamePack.AbilityControl[AbilityId.FromInt32(slot)].GetControlType(Unit.Troop).Contains(AbilityControlTypes.CombatAction) && gamePack.AbilityControl[AbilityId.FromInt32(slot)].GetCombatMode(Unit.Troop) != CombatMode.Melee)
                {
                    Abilities.Insert(CombatAbilityCount, item: ability);
                    CombatAbilityCount += 1;
                }
                else
                {
                    Abilities.Add(ability);
                }
            }
        }
    }

    // AoWTC.pas:3910
    public void ListAbilities(DelphiStringCollection names, DelphiStringCollection? types, DelphiStringCollection? sources)
    {
        names.Clear();
        types?.Clear();

        sources?.Clear();

        GameEngine engine = GetEngine();
        for (int i = 0, last = Abilities.Count - 1; i <= last; i++)
        {
            CombatAbilityRef ability = Abilities[i];
            _ = names.AddObject(engine.GamePack.AbilityControl[ability.Ability].GetName(Unit.Troop), item: IntToObject(Abilities[i].Ability.Value));
            if (types is not null)
            {
                CombatAbilityRef ability2 = Abilities[i];
                AbilityType abilityType = engine.GamePack.AbilityControl[ability2.Ability].GetAbilityType();
                _ = types.Add(AbilityRules.TranslateResourceString(engine, S: GameTables.AbilityTypeTexts[(int)abilityType]));
            }

            if (sources is not null)
            {
                CombatAbilityRef ability2 = Abilities[i];
                _ = sources.Add(engine.GamePack.AbilityControl[ability2.Ability].GetSourceName(Unit.Troop));
            }
        }
    }

    // AoWTC.pas:3923
    public void SetAction(SpriteAction action)
    {
        ActionDone = false;
        switch (action)
        {
            case SpriteAction.StepUp:
            case SpriteAction.StepBack:
                ActionFrame = 0;
                break;
            case SpriteAction.RoundAttack:
            case SpriteAction.RoundAttackHit:
                if (Action is not SpriteAction.RoundAttack and not SpriteAction.RoundAttackHit)
                {
                    ActionFrame = -1;
                }

                break;
            case SpriteAction.Move:
            case SpriteAction.MeleeHit:
            case SpriteAction.MeleeMiss:
            case SpriteAction.Ability:
            case SpriteAction.Hit:
            case SpriteAction.Killed:
            case SpriteAction.Busy:
            case SpriteAction.FreeStruck:
            case SpriteAction.BreathAttack:
            default:
                ActionFrame = -1;
                break;
        }

        Action = action;
    }

    // AoWTC.pas:3935
    public bool AbilityTouchMoveTacticalBattle(MovePath path)
    {
        sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(Unit.GetPlayer());
        GameEngine engine = GetEngine();
        if (engine.StrategicMap.TokenManager.PlayerReady(PlayerId.FromOriginal(playerNumber)) && path.Count > 0)
        {
            if (path.Count > 1)
            {
                TokenEvent? tokenEvent = CreateTacticalBattleAbilityTouchMoveTokenEvent(Unit, path, abilityId: AbilityId.FromInt32(SelectedAbility));
                if (tokenEvent is not null)
                {
                    RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () =>
                    {
                        sbyte tokenPlayerNumber = (sbyte)PlayerIdExtensions.ToOriginal(Unit.GetPlayer());
                        GetEngine().StrategicMap.TokenManager.GetTokenControl(PlayerId.FromOriginal(tokenPlayerNumber)).AddEvent(tokenEvent);
                    });
                    return true;
                }
            }
            else
            {
                AbilityCombatInfo abilityInfo = default;
                engine.GamePack.AbilityControl[AbilityId.FromInt32(SelectedAbility)].GetCombatInfo(Unit.Troop, info: ref abilityInfo);
                if (abilityInfo.TargetTypes.Contains(CombatTargetTypes.Friend))
                {
                    PathStep stepForY = path[0];
                    _ = AbilityRangedTacticalBattle(path[0].Location.X.TruncateToUInt16(), stepForY.Location.Y.TruncateToUInt16());
                }
            }
        }

        return false;
    }

    // AoWTC.pas:3952
    public bool AbilityRangedTacticalBattle(int x, int y)
    {
        sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(Unit.GetPlayer());
        if (GetEngine().StrategicMap.TokenManager.PlayerReady(PlayerId.FromOriginal(playerNumber)))
        {
            CombatAbilityRangedTokenEvent? tokenEvent = CreateTacticalBattleAbilityRangedTokenEvent(Unit, x, y, abilityId: AbilityId.FromInt32(SelectedAbility), spellId: SelectedSpell);
            if (tokenEvent is not null)
            {
                RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () =>
                {
                    sbyte tokenPlayerNumber = (sbyte)PlayerIdExtensions.ToOriginal(Unit.GetPlayer());
                    GetEngine().StrategicMap.TokenManager.GetTokenControl(PlayerId.FromOriginal(tokenPlayerNumber)).AddEvent(tokenEvent);
                });
                return true;
            }
        }

        return false;
    }

    private static ImmutableArray<AbilityId> StatusAbilities { get; } = [AbilityId.Charmed, AbilityId.Dominated, AbilityId.Seduced, AbilityId.Stunned, AbilityId.Cursed, AbilityId.Entangled, AbilityId.Frozen, AbilityId.Poisoned, AbilityId.Webbed, AbilityId.Vertigo, AbilityId.Possessed, AbilityId.FireAura, AbilityId.Burning, AbilityId.TurnedUndead];

    public static void OriginalUnitAssert(string message, string fileName, int lineNumber) => Assert(false, message, file: fileName, line: lineNumber);

    private static TacticalBattleMeleeMoveTokenEvent? CreateTacticalBattleMeleeMoveTokenEvent(TacticalBattleUnit unit, MovePath path)
    {
        return RefCountedInitialization.Run(
            () => new TacticalBattleMeleeMoveTokenEvent(null),
            initialize: built =>
            {
                built.Holder = unit;
                _ = built.Setup(unit, path);
            });
    }

    private static CombatAbilityTouchMoveTokenEvent? CreateTacticalBattleAbilityTouchMoveTokenEvent(TacticalBattleUnit unit, MovePath path, AbilityId abilityId)
    {
        return RefCountedInitialization.Run(
            () => new CombatAbilityTouchMoveTokenEvent(null),
            initialize: built =>
            {
                built.Holder = unit;
                _ = built.Setup(unit, path);
                built.AbilityId = abilityId;
            });
    }

    private static CombatAbilityRangedTokenEvent? CreateTacticalBattleAbilityRangedTokenEvent(TacticalBattleUnit unit, int x, int y, AbilityId abilityId, int spellId)
    {
        return RefCountedInitialization.Run(
            () => new CombatAbilityRangedTokenEvent(null),
            initialize: built =>
            {
                built.Holder = unit;
                built.SourceX = unit.UnitHexSprite.HexX.TruncateToUInt16();
                built.SourceY = unit.UnitHexSprite.HexY.TruncateToUInt16();
                built.TargetX = x;
                built.TargetY = y;
                built.AbilityId = abilityId;
                built.SpellId = spellId;
            });
    }

    public enum SpriteAction : byte
    {
        Move = 0, MeleeHit = 1, MeleeMiss = 2, Ability = 3, Hit = 4, Killed = 5, StepUp = 6, StepBack = 7, Busy = 8, RoundAttack = 9, RoundAttackHit = 10, FreeStruck = 11, BreathAttack = 12
    }
}
