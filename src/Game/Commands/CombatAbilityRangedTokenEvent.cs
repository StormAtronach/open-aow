// Translated from CombatTE.pas.
using System.Globalization;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Combat.Actions;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Net;
using Aow.Game.World.Map;
using Aow.Rtl;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.Commands;

public class CombatAbilityRangedTokenEvent(CustomNode? owner) : TokenEvent(owner)
{

    // CombatTE.pas:917
    public new const int ClassId = 2_236_419;

    // The first step stores the unit, and the event ends when it finds none. The failure cleanup
    // tests it. A reader after that step uses ! because the step stored the unit.
    private TacticalBattleUnit? _unit = null;

    public AbilityId? AbilityId { get; set; } = default(AbilityId);
    public int SpellId { get; set; }
    public int SourceX { get; set; }
    public int SourceY { get; set; }
    public int TargetX { get; set; }
    public int TargetY { get; set; }

    private BattleEffectType _effectType;
    private int _strikeCount;
    private object? _sound;
    private int _delay;
    private int _strikeIndex;
    private int _state;

    // CombatTE.pas:920
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        AbilityId = persister.OptionalId("AbilityId", value: AbilityId, width: IdWidth.Int32, fallback: 0);
        SpellId = persister.Int32("SpellId", value: SpellId);
        TargetX = persister.UInt16("TargetX", value: TargetX);
        TargetY = persister.UInt16("TargetY", value: TargetY);
        SourceX = persister.UInt16("SourceX", value: SourceX);
        SourceY = persister.UInt16("SourceY", value: SourceY);
    }

    // The battle closes while the effect plays: the looped sound ends with the event (deviations.md section 182).
    public override void Dispose()
    {
        StopSound();
        base.Dispose();
    }

    private void StopSound()
    {
        IDisposable? sound = _sound as IDisposable;
        _sound = null;
        sound?.Dispose();
    }

    // CombatTE.pas:931
    public override ExecuteResult Execute(TokenExecutor executor)
    {
        _ = base.Execute(executor);
        ExecuteResult result = ExecuteResult.Retry;
        bool reported = false;
        bool soundDisposed = false;
        bool selectionCleared = false;
        bool activationSpent = false;
        List<BattleEffectSprite> createdEffects = [];
        List<BattleEffectSprite> ranEffects = [];
        List<BattleEffectSprite> walkedEffects = [];
        List<CombatAction> pendingActions = [];
        try
        {
            int i;
            TacticalBattleUnitHexSprite? hexSprite;
            switch (_state)
            {
                case 0:
                    try
                    {
                        hexSprite = GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(SourceX, SourceY).FindOwnedChild<TacticalBattleUnitHexSprite>(TacticalBattleUnitHexSprite.ClassId);
                        if (hexSprite is null)
                        {
                            result = ExecuteResult.Done;
                        }
                        else
                        {
                            _unit = hexSprite.Unit;
                            _unit!.UnitHexSprite.Unselect();
                            _unit!.UnitHexSprite.SelectedAbility = AbilityIdExtensions.ToOriginal(AbilityId);
                            _unit!.UnitHexSprite.SelectedSpell = SpellId;
                            _effectType = AbilityId == Magic.Abilities.AbilityId.SpellCasting ? TacticalTables.SpellTypes[SpellId] : TacticalTables.AbilityTypes[AbilityIdExtensions.ToOriginal(AbilityId)];

                            if (AbilityId == Magic.Abilities.AbilityId.SpellCasting)
                            {
                                GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.FromRawOrNull(SpellId)].CombatSpellCast(_unit!);
                            }

                            CombatMap combatMap = GetEngine().CombatMap;
                            bool isExplored = !combatMap.ExplorationEnabled;
                            if (!isExplored)
                            {
                                int hexY = _unit!.UnitHexSprite.HexY;
                                int hexX = _unit!.UnitHexSprite.HexX;
                                isExplored = combatMap.MapContainer.GetField(hexX, hexY, 0).GetExplored(combatMap.SeatedPlayer);
                            }

                            if (isExplored)
                            {
                                int hexY = _unit!.UnitHexSprite.HexY;
                                int hexX = _unit!.UnitHexSprite.HexX;
                                combatMap.MakeVisible(hexX, hexY, 0, radius: 2);
                            }

                            switch (_effectType)
                            {
                                case BattleEffectType.Breath:
                                    _strikeCount = 20;
                                    break;
                                case BattleEffectType.ScreenNESW:
                                    _strikeCount = 10;
                                    break;
                                case BattleEffectType.ScreenNS:
                                    _strikeCount = SpellId switch
                                    {
                                        Magic.Spells.SpellId.Values.GreatHail => 21,
                                        Magic.Spells.SpellId.Values.Ooze => 19,
                                        _ => 35,
                                    };
                                    break;
                                case BattleEffectType.ShockWave:
                                    TargetX = SourceX;
                                    TargetY = SourceY;
                                    _strikeCount = 1;
                                    break;
                                case BattleEffectType.Touch:
                                    _strikeCount = 1;
                                    break;
                                case BattleEffectType.Swarm:
                                case BattleEffectType.ScreenSwarm:
                                    _strikeCount = 30;
                                    break;
                                case BattleEffectType.None:
                                case BattleEffectType.Arrow:
                                case BattleEffectType.Rock:
                                case BattleEffectType.Comet:
                                case BattleEffectType.CometBall:
                                case BattleEffectType.Effect:
                                case BattleEffectType.FBExplosion:
                                case BattleEffectType.Ray:
                                case BattleEffectType.Chain:
                                case BattleEffectType.SFOverlay:
                                case BattleEffectType.DamLightning:
                                case BattleEffectType.DamFire:
                                case BattleEffectType.DamPoison:
                                case BattleEffectType.DamMagic:
                                case BattleEffectType.DamHoly:
                                case BattleEffectType.DamDeath:
                                case BattleEffectType.DamCold:
                                case BattleEffectType.SacredWrath:
                                case BattleEffectType.SWComet:
                                case BattleEffectType.Dispel:
                                case BattleEffectType.WallSmoke:
                                case BattleEffectType.Blood:
                                case BattleEffectType.AltArrow:
                                case BattleEffectType.Tremors:
                                case BattleEffectType.Geyser:
                                case BattleEffectType.GeyserWater:
                                case BattleEffectType.HailImpact:
                                case BattleEffectType.Cloud:
                                case BattleEffectType.CloudPuff:
                                case BattleEffectType.HitGround:
                                case BattleEffectType.HitWater:
                                case BattleEffectType.HighPrayer:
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
                                    if (AbilityId == Magic.Abilities.AbilityId.SpellCasting)
                                    {
                                        SpellCombatInfo info = default;
                                        GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.FromRawOrNull(SpellId)].GetCombatInfo(_unit!.Troop, ref info);
                                        _strikeCount = info.RepeatCount;
                                    }
                                    else
                                    {
                                        _strikeCount = GetEngine().GamePack.AbilityControl.GetAbility<RangedAttackAbility>(Magic.Abilities.AbilityId.FromInt32(AbilityIdExtensions.ToOriginal(AbilityId))).GetAttackRepeatRangedAttack(_unit!.Troop);
                                    }

                                    break;
                            }

                            switch (_effectType)
                            {
                                case BattleEffectType.Tremors:
                                    _sound = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.FromRawOrNull(SpellId)].CastSounds.Play(0, volume: 64, looped: true, delay: 0, panning: SamplePanning.Center, callback: null);
                                    NextStrike(createdEffects);
                                    break;
                                case BattleEffectType.ScreenSwarm:
                                    _sound = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.FromRawOrNull(SpellId)].CastSounds.Play(2, volume: 64, looped: true, delay: 0, panning: SamplePanning.Center, callback: null);
                                    {
                                        i = 0;
                                        int last = _strikeCount - 1;
                                        for (; i <= last; i += 1)
                                        {
                                            NextStrike(createdEffects);
                                        }
                                    }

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
                                case BattleEffectType.ScreenNESW:
                                case BattleEffectType.ScreenNS:
                                case BattleEffectType.Ray:
                                case BattleEffectType.Chain:
                                case BattleEffectType.Swarm:
                                case BattleEffectType.SFOverlay:
                                case BattleEffectType.DamLightning:
                                case BattleEffectType.DamFire:
                                case BattleEffectType.DamPoison:
                                case BattleEffectType.DamMagic:
                                case BattleEffectType.DamHoly:
                                case BattleEffectType.DamDeath:
                                case BattleEffectType.DamCold:
                                case BattleEffectType.SacredWrath:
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
                                case BattleEffectType.HighPrayer:
                                case BattleEffectType.PrayerGlow:
                                case BattleEffectType.Resurrect:
                                case BattleEffectType.FrostBeam:
                                case BattleEffectType.Frost:
                                case BattleEffectType.MindDecay:
                                case BattleEffectType.DecayLeg:
                                case BattleEffectType.ShockWave:
                                case BattleEffectType.DecayComet:
                                case BattleEffectType.SacFlame:
                                case BattleEffectType.Winds:
                                case BattleEffectType.SacFire:
                                case BattleEffectType.BreathDam:
                                default:
                                    NextStrike(createdEffects);
                                    break;
                            }

                            _unit!.MovePoints = 0;
                            _state += 1;
                        }
                    }
                    catch (Exception exception)
                    {
                        Fail(exception, stage: "Start");
                    }

                    break;
                case 1:
                    try
                    {
                        int effectIndex = 0;
                        int x = default;
                        int y = default;
                        while (effectIndex < GetEngine().CombatMap.Effects.Count)
                        {
                            int endX;
                            int endY;
                            BattleEffectSprite effect = GetEngine().CombatMap.Effects[effectIndex];
                            walkedEffects.Add(effect);
                            if (effect.AbilityIndex == Magic.Abilities.AbilityId.SpellCasting && Magic.Spells.SpellId.FromRawOrNull(effect.SpellIndex) == Magic.Spells.SpellId.Fireball)
                            {
                                if (effect.EffectType == BattleEffectType.Rock)
                                {
                                    if (effect.Done)
                                    {
                                        effect.EffectType = BattleEffectType.FBExplosion;
                                        effect.Done = false;
                                        while (effect.Path.Count > 1)
                                        {
                                            effect.Path.Delete(0);
                                        }
                                    }
                                }
                                else
                                {
                                    switch (effect.Frame)
                                    {
                                        case 5:
                                            Point3D? path = effect.Path[0];
                                            HexGeometry.PixelToHex(effect.Path[0].X, vertical: path.Y, out endX, out endY);
                                            Spell fireballSpell = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.Fireball];
                                            CombatStrike fireballStrike = new(_unit!);
                                            {
                                                i = 0;
                                                for (; i <= 6; i += 1)
                                                {
                                                    HexGeometry.CenterHexNumberToHex(endX, endY, hexNumber: i, ref x, ref y);
                                                    GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(x, y).Visit<ICombatStrikeTarget>((target, visit) => target.TakeSpellStrike(fireballSpell, strike: fireballStrike, visit: visit));
                                                    EffectPaths.CreateFire(50, x, y, engine: GetEngine());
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
                                if (effect.AbilityIndex == Magic.Abilities.AbilityId.SpellCasting && Magic.Spells.SpellId.FromRawOrNull(effect.SpellIndex) == Magic.Spells.SpellId.ChainLightning)
                                {
                                    if (effect.Frame != -1 && effect.Path[effect.Frame].Z == 15)
                                    {
                                        Point3D? path = effect.Path[effect.Frame];
                                        HexGeometry.PixelToHex(effect.Path[effect.Frame].X, vertical: path.Y, out x, out y);
                                        hexSprite = GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(x, y).FindOwnedChild<TacticalBattleUnitHexSprite>(TacticalBattleUnitHexSprite.ClassId);
                                        if (hexSprite is not null)
                                        {
                                            GetEngine().Random.Seed = GetEngine().StrategicMap.Random(16777215);
                                            // Spell 107 builds a damage action. Another action class fails in the typed create.
                                            DamageCombatAction damage = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.FromRawOrNull(effect.SpellIndex)].CreateCombatAction<DamageCombatAction>(_unit!, target: hexSprite.Unit, chargeMana: false);
                                            effect.CombatAction = damage;
                                            pendingActions.Add(damage);
                                            int hexY = hexSprite.HexY;
                                            HexGeometry.HexToPixel(hexSprite.HexX, hexY, out i, out x);
                                            if ((damage.DamageTypes & ~damage.Effects) != DamageTypes.None)
                                            {
                                                CombatEvents.MakeDamageEffectHexSpriteList(i, x, damageTypes: damage.DamageTypes & ~damage.Effects, isResisted: false, engine: GetEngine());
                                            }

                                            if (damage.Effects != DamageTypes.None)
                                            {
                                                CombatEvents.MakeDamageEffectHexSpriteList(i, x, damageTypes: damage.Effects, isResisted: true, engine: GetEngine());
                                            }

                                            ranEffects.Add(effect);
                                            GetEngine().CombatMap.Combat.ExecuteCombatAction(effect.CombatAction);
                                            CombatAction chainAction = effect.CombatAction;
                                            effect.CombatAction = null;
                                            _ = pendingActions.Remove(chainAction);
                                            _ = chainAction.Release();
                                        }
                                    }
                                }
                                else
                                {
                                    if (effect.AbilityIndex == Magic.Abilities.AbilityId.SpellCasting && Magic.Spells.SpellId.FromRawOrNull(effect.SpellIndex) == Magic.Spells.SpellId.Tremors)
                                    {
                                        switch (effect.Frame)
                                        {
                                            case 89:
                                                Spell tremorsSpell = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.Tremors];
                                                CombatStrike tremorsStrike = new(_unit!, singleImpactSound: true);
                                                {
                                                    i = 6;
                                                    for (; i <= 59; i += 1)
                                                    {
                                                        x = 6;
                                                        for (; x <= 52; x += 1)
                                                        {
                                                            GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(i, x).Visit<ICombatStrikeTarget>((target, visit) => target.TakeSpellStrike(tremorsSpell, strike: tremorsStrike, visit: visit));
                                                        }
                                                    }
                                                }

                                                break;
                                            default:
                                                break;
                                        }
                                    }
                                    else
                                    {
                                        if (effect.AbilityIndex == Magic.Abilities.AbilityId.SpellCasting && effect.EffectType == BattleEffectType.Resurrect && (Magic.Spells.SpellId.FromRawOrNull(effect.SpellIndex) == Magic.Spells.SpellId.AnimateDead || Magic.Spells.SpellId.FromRawOrNull(effect.SpellIndex) == Magic.Spells.SpellId.RecallSpirits))
                                        {
                                            switch (effect.Frame)
                                            {
                                                case 0:
                                                    SpellId? beginResurrectionSpellId = Magic.Spells.SpellId.FromRawOrNull(SpellId);
                                                    {
                                                        i = 0;
                                                        for (; i <= 6; i += 1)
                                                        {
                                                            HexGeometry.CenterHexNumberToHex(TargetX, TargetY, hexNumber: i, ref x, ref y);
                                                            GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(x, y).Visit<TacticalBattleCorpseHexSprite>((corpse, visit) => corpse.BeginResurrection(beginResurrectionSpellId, visit: visit));
                                                        }
                                                    }

                                                    break;
                                                case 99:
                                                    CombatUnit casterUnit = _unit!;
                                                    SpellId? endResurrectionSpellId = Magic.Spells.SpellId.FromRawOrNull(SpellId);
                                                    {
                                                        i = 0;
                                                        for (; i <= 6; i += 1)
                                                        {
                                                            HexGeometry.CenterHexNumberToHex(TargetX, TargetY, hexNumber: i, ref x, ref y);
                                                            GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(x, y).Visit<TacticalBattleCorpseHexSprite>((corpse, visit) => corpse.EndResurrection(casterUnit, spellId: endResurrectionSpellId, visit: visit));
                                                        }
                                                    }

                                                    break;
                                                default:
                                                    break;
                                            }
                                        }
                                        else
                                        {
                                            if (effect.AbilityIndex == Magic.Abilities.AbilityId.SpellCasting && Magic.Spells.SpellId.FromRawOrNull(effect.SpellIndex) == Magic.Spells.SpellId.DiseaseCloud)
                                            {
                                                switch (effect.Frame)
                                                {
                                                    case 199:
                                                        Spell diseaseCloudSpell = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.DiseaseCloud];
                                                        CombatStrike diseaseCloudStrike = new(_unit!);
                                                        {
                                                            i = 0;
                                                            for (; i <= 6; i += 1)
                                                            {
                                                                HexGeometry.CenterHexNumberToHex(TargetX, TargetY, hexNumber: i, ref x, ref y);
                                                                GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(x, y).Visit<ICombatStrikeTarget>((target, visit) => target.TakeSpellStrike(diseaseCloudSpell, strike: diseaseCloudStrike, visit: visit));
                                                            }
                                                        }

                                                        break;
                                                    default:
                                                        break;
                                                }
                                            }
                                            else
                                            {
                                                if (effect.AbilityIndex == Magic.Abilities.AbilityId.SpellCasting && Magic.Spells.SpellId.FromRawOrNull(effect.SpellIndex) == Magic.Spells.SpellId.ShockWave)
                                                {
                                                    switch (effect.Frame)
                                                    {
                                                        case 175:
                                                            Spell innerRingSpell = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.ShockWave];
                                                            CombatStrike innerRingStrike = new(_unit!);
                                                            {
                                                                i = 1;
                                                                for (; i <= 6; i += 1)
                                                                {
                                                                    HexGeometry.CenterHexNumberToHex(TargetX, TargetY, hexNumber: i, ref x, ref y);
                                                                    GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(x, y).Visit<ICombatStrikeTarget>((target, visit) => target.TakeSpellStrike(innerRingSpell, strike: innerRingStrike, visit: visit));
                                                                }
                                                            }

                                                            break;
                                                        case 200:
                                                            Spell middleRingSpell = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.ShockWave];
                                                            CombatStrike middleRingStrike = new(_unit!);
                                                            {
                                                                i = 7;
                                                                for (; i <= 18; i += 1)
                                                                {
                                                                    HexGeometry.CenterHexNumberToHex(TargetX, TargetY, hexNumber: i, ref x, ref y);
                                                                    GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(x, y).Visit<ICombatStrikeTarget>((target, visit) => target.TakeSpellStrike(middleRingSpell, strike: middleRingStrike, visit: visit));
                                                                }
                                                            }

                                                            break;
                                                        case 225:
                                                            Spell outerRingSpell = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.ShockWave];
                                                            CombatStrike outerRingStrike = new(_unit!);
                                                            {
                                                                i = 19;
                                                                for (; i <= 36; i += 1)
                                                                {
                                                                    HexGeometry.CenterHexNumberToHex(TargetX, TargetY, hexNumber: i, ref x, ref y);
                                                                    GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(x, y).Visit<ICombatStrikeTarget>((target, visit) => target.TakeSpellStrike(outerRingSpell, strike: outerRingStrike, visit: visit));
                                                                }
                                                            }

                                                            break;
                                                        default:
                                                            break;
                                                    }
                                                }
                                                else
                                                {
                                                    if (effect.AbilityIndex == Magic.Abilities.AbilityId.SpellCasting && Magic.Spells.SpellId.FromRawOrNull(effect.SpellIndex) == Magic.Spells.SpellId.SacrificialFlame)
                                                    {
                                                        switch (effect.Frame)
                                                        {
                                                            case 100:
                                                                int hexY = _unit!.UnitHexSprite.HexY;
                                                                EffectPaths.CreateFire(50, _unit!.UnitHexSprite.HexX, hexY, engine: GetEngine());
                                                                int unitHexY = _unit!.UnitHexSprite.HexY;
                                                                int hexX = _unit!.UnitHexSprite.HexX;
                                                                Spell casterHexSpell = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.SacrificialFlame];
                                                                CombatStrike casterHexStrike = new(_unit!);
                                                                GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(hexX, unitHexY).Visit<ICombatStrikeTarget>((target, visit) => target.TakeSpellStrike(casterHexSpell, strike: casterHexStrike, visit: visit));
                                                                break;
                                                            case 175:
                                                                Spell sacrificialFlameSpell = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.SacrificialFlame];
                                                                CombatStrike sacrificialFlameStrike = new(_unit!);
                                                                {
                                                                    i = 0;
                                                                    for (; i <= 18; i += 1)
                                                                    {
                                                                        HexGeometry.CenterHexNumberToHex(TargetX, TargetY, hexNumber: i, ref x, ref y);
                                                                        GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(x, y).Visit<ICombatStrikeTarget>((target, visit) => target.TakeSpellStrike(sacrificialFlameSpell, strike: sacrificialFlameStrike, visit: visit));
                                                                        EffectPaths.CreateFire(50, x, y, engine: GetEngine());
                                                                    }
                                                                }

                                                                break;
                                                            default:
                                                                break;
                                                        }
                                                    }
                                                    else
                                                    {
                                                        if (effect.AbilityIndex == Magic.Abilities.AbilityId.SpellCasting && Magic.Spells.SpellId.FromRawOrNull(effect.SpellIndex) == Magic.Spells.SpellId.Terror && effect.Target is not null)
                                                        {
                                                            i = 0;
                                                            int last = GetEngine().CombatMap.Combat.CombatData.GetCount() - 1;
                                                            for (; i <= last; i += 1)
                                                            {
                                                                CombatMap engineCombatMap = GetEngine().CombatMap;
                                                                if (engineCombatMap.Combat.CombatData.GetObjects(i) is not null && engineCombatMap.Combat.CombatData.GetObjects(i) is CombatUnit && engineCombatMap.Combat.CombatData.GetObjects(i).Side != _unit!.Side && engineCombatMap.Combat.CombatData.GetObjects(i).GetEnabled() && engineCombatMap.Combat.CombatData.GetObjects<TacticalBattleUnit>(i).UnitHexSpriteOrNull is not null)
                                                                {
                                                                    GetEngine().Random.Seed = GetEngine().StrategicMap.Random(16777215);
                                                                    CombatObject combatObject = GetEngine().CombatMap.Combat.CombatData.GetObjects(i);
                                                                    // Terror builds TacticalBattleTerrorCombatAction. CombatTE.pas casts that object to the exclusive class and reads the success flag. The flag is on this action.
                                                                    CombatAction? action = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.FromRawOrNull(SpellId)].CreateCombatAction(_unit!, target: combatObject, chargeMana: false);
                                                                    if (action is not null)
                                                                    {
                                                                        pendingActions.Add(action);
                                                                        if (action is TacticalBattleTerrorCombatAction { Succeeded: true })
                                                                        {
                                                                            GetEngine().CombatMap.Combat.CombatData.GetObjects<TacticalBattleUnit>(i).UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.Hit);
                                                                        }

                                                                        GetEngine().CombatMap.Combat.ExecuteCombatAction(action);
                                                                        _ = pendingActions.Remove(action);
                                                                        _ = action.Release();
                                                                    }
                                                                }
                                                            }

                                                            effect.Target = null;
                                                        }
                                                        else
                                                        {
                                                            if (effect.AbilityIndex == Magic.Abilities.AbilityId.SpellCasting && Magic.Spells.SpellId.FromRawOrNull(effect.SpellIndex) == Magic.Spells.SpellId.FrostBeam)
                                                            {
                                                                switch (effect.Frame)
                                                                {
                                                                    case 2_999:
                                                                        Spell frostBeamSpell = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.FrostBeam];
                                                                        CombatStrike frostBeamStrike = new(_unit!);
                                                                        {
                                                                            i = 0;
                                                                            for (; i <= 6; i += 1)
                                                                            {
                                                                                HexGeometry.CenterHexNumberToHex(TargetX, TargetY, hexNumber: i, ref x, ref y);
                                                                                GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(x, y).Visit<ICombatStrikeTarget>((target, visit) => target.TakeSpellStrike(frostBeamSpell, strike: frostBeamStrike, visit: visit));
                                                                            }
                                                                        }

                                                                        break;
                                                                    default:
                                                                        break;
                                                                }
                                                            }
                                                            else
                                                            {
                                                                if (effect.EffectType == BattleEffectType.SacredWrath && effect.AbilityIndex == Magic.Abilities.AbilityId.SpellCasting && Magic.Spells.SpellId.FromRawOrNull(effect.SpellIndex) == Magic.Spells.SpellId.SacredWrath)
                                                                {
                                                                    switch (effect.Frame)
                                                                    {
                                                                        case 5:
                                                                            {
                                                                                i = 0;
                                                                                CombatMap getCountCombatMap = GetEngine().CombatMap;
                                                                                int last = getCountCombatMap.Combat.CombatData.GetCount() - 1;
                                                                                for (; i <= last; i += 1)
                                                                                {
                                                                                    if (getCountCombatMap.Combat.CombatData.GetObjects(i) is CombatUnit && getCountCombatMap.Combat.CombatData.GetObjects(i).GetEnabled())
                                                                                    {
                                                                                        hexSprite = getCountCombatMap.Combat.CombatData.GetObjects<TacticalBattleUnit>(i).UnitHexSpriteOrNull;
                                                                                        if (hexSprite is not null)
                                                                                        {
                                                                                            BattleEffectSprite extraEffect = getCountCombatMap.AddEffect(BattleEffectType.SWComet);
                                                                                            createdEffects.Add(extraEffect);
                                                                                            extraEffect.AbilityIndex = Magic.Abilities.AbilityId.FromInt32(AbilityIdExtensions.ToOriginal(AbilityId));
                                                                                            extraEffect.SpellIndex = SpellId;
                                                                                            extraEffect.Target = hexSprite.Unit;
                                                                                        }
                                                                                    }
                                                                                }
                                                                            }

                                                                            break;
                                                                        default:
                                                                            break;
                                                                    }
                                                                }
                                                                else
                                                                {
                                                                    if (effect.Done && effect.Target is not null && effect.Target.GetEnabled())
                                                                    {
                                                                        i = 0;
                                                                        GetEngine().Random.Seed = GetEngine().StrategicMap.Random(16777215);
                                                                        effect.CombatAction = AbilityId == Magic.Abilities.AbilityId.SpellCasting
                                                                            ? GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.FromRawOrNull(SpellId)].CreateCombatAction(_unit!, effect.Target, chargeMana: false)
                                                                            : GetEngine().GamePack.AbilityControl[Magic.Abilities.AbilityId.FromInt32(AbilityIdExtensions.ToOriginal(AbilityId))].CreateRangedCombatAction(_unit!, target: effect.Target);
                                                                        if (effect.CombatAction is not null)
                                                                        {
                                                                            pendingActions.Add(effect.CombatAction);
                                                                        }

                                                                        if (effect.CombatAction is DamageCombatAction damage)
                                                                        {
                                                                            i = damage.Damage;
                                                                            int hexY = effect.Target.UnitHexSprite.HexY;
                                                                            HexGeometry.HexToPixel(effect.Target.UnitHexSprite.HexX, hexY, out x, out y);
                                                                            if ((damage.DamageTypes & ~damage.Effects) != DamageTypes.None)
                                                                            {
                                                                                CombatEvents.MakeDamageEffectHexSpriteList(x, y, damageTypes: damage.DamageTypes & ~damage.Effects, isResisted: false, engine: GetEngine());
                                                                            }

                                                                            if (damage.Effects != DamageTypes.None)
                                                                            {
                                                                                CombatEvents.MakeDamageEffectHexSpriteList(x, y, damageTypes: damage.Effects, isResisted: true, engine: GetEngine());
                                                                            }
                                                                        }
                                                                        else
                                                                        {
                                                                            if (effect.CombatAction is EntangleSpellCombatAction { Succeeded: true })
                                                                            {
                                                                                effect.Target.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.Hit);
                                                                            }
                                                                            else
                                                                            {
                                                                                if (effect.CombatAction is MindDecayCombatAction { Succeeded: true })
                                                                                {
                                                                                    effect.Target.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.Hit);
                                                                                }
                                                                            }
                                                                        }

                                                                        if (i > 0)
                                                                        {
                                                                            effect.Target.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.Hit);
                                                                            TacticalBattleUnit.MakeHitBlood(effect.Target, damage: i);
                                                                            effect.Cancelled = true;
                                                                        }
                                                                    }

                                                                    if (effect.Done)
                                                                    {
                                                                        int count = effect.Path.Count;
                                                                        Point3D? path = effect.Path[count - 1];
                                                                        int pathCount = effect.Path.Count;
                                                                        HexGeometry.PixelToHex(effect.Path[pathCount - 1].X, vertical: path.Y, out endX, out endY);
                                                                        if (effect.CombatAction is not null && effect.Target is not null)
                                                                        {
                                                                            ranEffects.Add(effect);
                                                                            GetEngine().CombatMap.Combat.ExecuteCombatAction(effect.CombatAction);
                                                                            CombatAction executed = effect.CombatAction;
                                                                            effect.CombatAction = null;
                                                                            _ = pendingActions.Remove(executed);
                                                                            _ = executed.Release();
                                                                            if (!effect.Target.GetEnabled())
                                                                            {
                                                                                i = 0;
                                                                                CombatMap effectsCombatMap = GetEngine().CombatMap;
                                                                                int last = effectsCombatMap.Effects.Count - 1;
                                                                                for (; i <= last; i += 1)
                                                                                {
                                                                                    if (i != effectIndex)
                                                                                    {
                                                                                        if (effectsCombatMap.Effects[i].Target == effect.Target)
                                                                                        {
                                                                                            effectsCombatMap.Effects[i].Target = null;
                                                                                        }
                                                                                    }
                                                                                }
                                                                            }
                                                                        }
                                                                        else
                                                                        {
                                                                            if (endX > -1)
                                                                            {
                                                                                switch (effect.AbilityIndex.Value)
                                                                                {
                                                                                    case Magic.Abilities.AbilityId.Values.FlameThrowing:
                                                                                    case >= Magic.Abilities.AbilityId.Values.FireBreath and <= Magic.Abilities.AbilityId.Values.GasBreath:
                                                                                        if (effect.TargetX > 0)
                                                                                        {
                                                                                            Ability breathAbility = GetEngine().GamePack.AbilityControl[effect.AbilityIndex];
                                                                                            CombatStrike breathAbilityStrike = new(_unit!);
                                                                                            GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(effect.TargetX, effect.TargetY).Visit<ICombatStrikeTarget>((target, visit) => target.TakeAbilityStrike(breathAbility, strike: breathAbilityStrike, visit: visit));
                                                                                        }

                                                                                        break;
                                                                                    case Magic.Abilities.AbilityId.Values.HurlBoulder:
                                                                                        Ability hurlBoulderAbility = GetEngine().GamePack.AbilityControl[Magic.Abilities.AbilityId.HurlBoulder];
                                                                                        CombatStrike hurlBoulderStrike = new(_unit!);
                                                                                        GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(endX, endY).Visit<ICombatStrikeTarget>((target, visit) => target.TakeAbilityStrike(hurlBoulderAbility, strike: hurlBoulderStrike, visit: visit));
                                                                                        break;
                                                                                    case Magic.Abilities.AbilityId.Values.FireCannon:
                                                                                        Ability fireCannonAbility = GetEngine().GamePack.AbilityControl[Magic.Abilities.AbilityId.FireCannon];
                                                                                        CombatStrike fireCannonStrike = new(_unit!);
                                                                                        GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(endX, endY).Visit<ICombatStrikeTarget>((target, visit) => target.TakeAbilityStrike(fireCannonAbility, strike: fireCannonStrike, visit: visit));
                                                                                        break;
                                                                                    case Magic.Abilities.AbilityId.Values.CallFlames:
                                                                                        Ability callFlamesAbility = GetEngine().GamePack.AbilityControl[Magic.Abilities.AbilityId.CallFlames];
                                                                                        CombatStrike callFlamesAbilityStrike = new(_unit!);
                                                                                        GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(endX, endY).Visit<ICombatStrikeTarget>((target, visit) => target.TakeAbilityStrike(callFlamesAbility, strike: callFlamesAbilityStrike, visit: visit));
                                                                                        EffectPaths.CreateFire(100, endX, endY, engine: GetEngine());
                                                                                        break;
                                                                                    case Magic.Abilities.AbilityId.Values.SpellCasting:
                                                                                        switch (effect.EffectType)
                                                                                        {
                                                                                            case BattleEffectType.Breath:
                                                                                                if (effect.TargetX > 0)
                                                                                                {
                                                                                                    Spell breathSpell = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.FromRawOrNull(effect.SpellIndex)];
                                                                                                    CombatStrike breathSpellStrike = new(_unit!);
                                                                                                    GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(effect.TargetX, effect.TargetY).Visit<ICombatStrikeTarget>((target, visit) => target.TakeSpellStrike(breathSpell, strike: breathSpellStrike, visit: visit));
                                                                                                }

                                                                                                break;
                                                                                            case BattleEffectType.ScreenNS:
                                                                                                switch (effect.SpellIndex)
                                                                                                {
                                                                                                    case Magic.Spells.SpellId.Values.GreatHail:
                                                                                                        Spell greatHailSpell = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.GreatHail];
                                                                                                        CombatStrike greatHailStrike = new(_unit!);
                                                                                                        GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(endX, endY).Visit<ICombatStrikeTarget>((target, visit) => target.TakeSpellStrike(greatHailSpell, strike: greatHailStrike, visit: visit));
                                                                                                        break;
                                                                                                    case Magic.Spells.SpellId.Values.Ooze:
                                                                                                        if (GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(endX, endY).TerrainNumber != TerrainType.Water.ToOriginal() && GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(endX, endY).TerrainNumber != TerrainType.UndergroundWater.ToOriginal() && GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(endX, endY).OverlayType != OverlayType.Hill && GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(endX, endY).OverlayType != OverlayType.Ooze && GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(endX, endY).OverlayType != OverlayType.Obstacle && GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(endX, endY).TerrainNumber != TerrainType.Lava.ToOriginal() && GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(endX, endY).TerrainNumber != TerrainType.Border.ToOriginal() && GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(endX, endY).TerrainNumber != TerrainType.Earth.ToOriginal())
                                                                                                        {
                                                                                                            TacticalBattleOozeHexSprite ooze = new(null) { Holder = CreationHolder() };
                                                                                                            _ = GetEngine().CombatMap.PlaceHex(ooze, endX, endY, L: 0);
                                                                                                        }

                                                                                                        break;
                                                                                                    default:
                                                                                                        break;
                                                                                                }

                                                                                                break;
                                                                                            case BattleEffectType.Effect:
                                                                                                switch (effect.SpellIndex)
                                                                                                {
                                                                                                    case Magic.Spells.SpellId.Values.CallFlames:
                                                                                                        Spell callFlamesSpell = GetEngine().GamePack.SpellControl[Magic.Spells.SpellId.CallFlames];
                                                                                                        CombatStrike callFlamesSpellStrike = new(_unit!);
                                                                                                        GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(endX, endY).Visit<ICombatStrikeTarget>((target, visit) => target.TakeSpellStrike(callFlamesSpell, strike: callFlamesSpellStrike, visit: visit));
                                                                                                        EffectPaths.CreateFire(100, endX, endY, engine: GetEngine());
                                                                                                        break;
                                                                                                    default:
                                                                                                        break;
                                                                                                }

                                                                                                break;
                                                                                            case BattleEffectType.None:
                                                                                            case BattleEffectType.Arrow:
                                                                                            case BattleEffectType.Rock:
                                                                                            case BattleEffectType.Comet:
                                                                                            case BattleEffectType.Touch:
                                                                                            case BattleEffectType.CometBall:
                                                                                            case BattleEffectType.FBExplosion:
                                                                                            case BattleEffectType.ScreenNESW:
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
                                                                                            case BattleEffectType.SacredWrath:
                                                                                            case BattleEffectType.SWComet:
                                                                                            case BattleEffectType.Dispel:
                                                                                            case BattleEffectType.WallSmoke:
                                                                                            case BattleEffectType.Blood:
                                                                                            case BattleEffectType.AltArrow:
                                                                                            case BattleEffectType.Tremors:
                                                                                            case BattleEffectType.Geyser:
                                                                                            case BattleEffectType.GeyserWater:
                                                                                            case BattleEffectType.HailImpact:
                                                                                            case BattleEffectType.Cloud:
                                                                                            case BattleEffectType.CloudPuff:
                                                                                            case BattleEffectType.HitGround:
                                                                                            case BattleEffectType.HitWater:
                                                                                            case BattleEffectType.HighPrayer:
                                                                                            case BattleEffectType.PrayerGlow:
                                                                                            case BattleEffectType.Resurrect:
                                                                                            case BattleEffectType.FrostBeam:
                                                                                            case BattleEffectType.Frost:
                                                                                            case BattleEffectType.MindDecay:
                                                                                            case BattleEffectType.DecayLeg:
                                                                                            case BattleEffectType.ShockWave:
                                                                                            case BattleEffectType.DecayComet:
                                                                                            case BattleEffectType.SacFlame:
                                                                                            case BattleEffectType.Winds:
                                                                                            case BattleEffectType.SacFire:
                                                                                            case BattleEffectType.BreathDam:
                                                                                            default:
                                                                                                break;
                                                                                        }

                                                                                        break;
                                                                                    default:
                                                                                        break;
                                                                                }
                                                                            }
                                                                        }
                                                                    }
                                                                }
                                                            }
                                                        }
                                                    }
                                                }
                                            }
                                        }
                                    }
                                }
                            }

                            effectIndex += 1;
                        }

                        if (GetEngine().CombatMap.Effects.Count == 0 && (_strikeIndex >= _strikeCount || !_unit!.GetEnabled()))
                        {
                            if (_unit!.GetEnabled())
                            {
                                _unit!.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.Move);
                            }

                            result = ExecuteResult.Done;
                        }

                        if (_unit!.GetEnabled())
                        {
                            if (_effectType == BattleEffectType.Breath)
                            {
                                NextStrike(createdEffects);
                            }
                            else if (GateSwitches.EmulateOriginalBugs || _strikeIndex < _strikeCount)
                            {
                                // The original draws and counts on until the last effect of the battle is gone, and the
                                // effects that an earlier event left end at another frame on each machine (deviations.md
                                // section 230).
                                if (_unit!.UnitHexSprite.ActionDone || (AbilityId == Magic.Abilities.AbilityId.SpellCasting && _delay <= 0))
                                {
                                    _delay = GetEngine().StrategicMap.Random(3) + 4;
                                }

                                TacticalArithmetic.SubtractFrom(ref _delay, amount: 1, procedure: "TCAbRangedTE.Execute");
                                if (_delay == 0)
                                {
                                    NextStrike(createdEffects);
                                }
                            }
                        }
                    }
                    catch (Exception exception)
                    {
                        Fail(exception, stage: "Execute");
                    }

                    break;
                default:
                    break;
            }

            if (result == ExecuteResult.Done && !reported)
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
        // logs that throw at debug and runs the later steps. GetEnabled is read apart from the
        // selection writes, so a throw from that read still clears the selection.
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

        void Guard(Action body)
        {
            try
            {
                body();
            }
            catch (Exception cleanupError)
            {
                HostLog.CaughtFailureAgain(RtlHost.Logger, error: cleanupError, text: "Error during Token");
            }
        }

        void FinishDone(bool failureEnd)
        {
            RunStep(failureEnd, isDone: ref soundDisposed, body: StopSound);
            RunStep(failureEnd, isDone: ref selectionCleared, body: () =>
            {
                if (TacticalArithmetic.ReadEnabled(_unit!, failureEnd))
                {
                    _unit!.UnitHexSprite.SelectedAbility = -1;
                    _unit!.UnitHexSprite.SelectedSpell = -1;
                    _unit!.UnitHexSprite.Unselect();
                    CombatMap getPlayersCombatMap = GetEngine().CombatMap;
                    if (_unit!.CombatPlayer == getPlayersCombatMap.CurrentCombatPlayer)
                    {
                        int hexX = _unit!.UnitHexSprite.HexX;
                        getPlayersCombatMap.Players.GetPlayers(getPlayersCombatMap.CurrentCombatPlayer).LastX = hexX;
                        int hexY = _unit!.UnitHexSprite.HexY;
                        getPlayersCombatMap.Players.GetPlayers(getPlayersCombatMap.CurrentCombatPlayer).LastY = hexY;
                    }
                }
            });
        }

        void Fail(Exception exception, string stage)
        {
            string DialogText() => stage.Length == 0 ? "Error during Token" : "Error during Token " + stage;
            string Caption() => "Error - TCRangedToken " + AbilityIdExtensions.ToOriginal(AbilityId).ToString(CultureInfo.InvariantCulture) + " " + SpellId.ToString(CultureInfo.InvariantCulture);
            if (exception is TacticalArithmeticOverflowException)
            {
                _ = TacticalArithmetic.EndTokenOnFailure(exception, dialogText: DialogText, caption: Caption, reported: ref reported);
                return;
            }

            result = ExecuteResult.Done;
            bool isFirst = !reported;
            _ = TacticalArithmetic.EndTokenOnFailure(exception, dialogText: DialogText, caption: Caption, reported: ref reported);
            if (!isFirst)
            {
                return;
            }

            RunStep(failureEnd: true, isDone: ref activationSpent, body: () => _unit?.MovePoints = 0);
            ReleaseCreated();
            FinishDone(failureEnd: true);
        }

        // An action can sit in the pending list and on an effect. Both holds are cleared, then that
        // action is released once. A walked effect from an earlier call loses its action only when
        // this call is the one releasing it. Effects created in this call that have not run are removed.
        void ReleaseCreated()
        {
            List<CombatAction> held = [];
            for (int index = 0; index < pendingActions.Count; index++)
            {
                CombatAction action = pendingActions[index];
                if (!Held(action))
                {
                    held.Add(action);
                }
            }

            for (int index = 0; index < createdEffects.Count; index++)
            {
                CombatAction? action = createdEffects[index].CombatAction;
                if (action is not null && !Held(action))
                {
                    held.Add(action);
                }

                createdEffects[index].CombatAction = null;
            }

            for (int index = 0; index < walkedEffects.Count; index++)
            {
                BattleEffectSprite walked = walkedEffects[index];
                if (walked.CombatAction is CombatAction walkedAction && Held(walkedAction))
                {
                    walked.CombatAction = null;
                }
            }

            pendingActions.Clear();
            for (int index = 0; index < held.Count; index++)
            {
                CombatAction action = held[index];
                Guard(body: () =>
                {
                    _ = action.Release();
                });
            }

            for (int index = 0; index < createdEffects.Count; index++)
            {
                BattleEffectSprite effect = createdEffects[index];
                if (ranEffects.Contains(effect))
                {
                    continue;
                }

                Guard(body: () =>
                {
                    CombatMap combatMap = GetEngine().CombatMap;
                    _ = combatMap.DynamicFixedVisibleHexSprite.RemoveChild(effect);
                    _ = combatMap.DynamicVisibleHexSprite.RemoveChild(effect);
                    effect.Dispose();
                    _ = combatMap.Effects.Remove(effect);
                });
            }

            bool Held(CombatAction action)
            {
                for (int index = 0; index < held.Count; index++)
                {
                    if (ReferenceEquals(held[index], action))
                    {
                        return true;
                    }
                }

                return false;
            }
        }
    }

    // CombatTE.pas:1373
    public void NextStrike(List<BattleEffectSprite>? created = null)
    {
        DelphiList<TacticalBattleUnit> usedTargets;
        int deltaX = default;
        int deltaY = default;
        int j = default;
        int k = default;
        TacticalBattleUnit? FindTarget(int x, int y)
        {
            TacticalBattleUnit? result = null;
            int bestDistance = 6;
            CombatMap combatMap = GetEngine().CombatMap;
            for (int objectIndex = 0, last = combatMap.Combat.CombatData.GetCount() - 1; objectIndex <= last; objectIndex++)
            {
                if (combatMap.Combat.CombatData.GetObjects(objectIndex) is CombatUnit && combatMap.Combat.CombatData.GetObjects(objectIndex).GetEnabled() && combatMap.Combat.CombatData.GetObjects(objectIndex).Side != _unit!.Side)
                {
                    bool isAvailable = true;
                    foreach (TacticalBattleUnit? unit in usedTargets)
                    {
                        if (combatMap.Combat.CombatData.GetObjects(objectIndex) == unit)
                        {
                            isAvailable = false;
                        }
                    }

                    if (isAvailable)
                    {
                        int hexY = combatMap.Combat.CombatData.GetObjects<TacticalBattleUnit>(objectIndex).UnitHexSprite.HexY;
                        int distance = HexGeometry.DeltaHexToRadius(x, y, combatMap.Combat.CombatData.GetObjects<TacticalBattleUnit>(objectIndex).UnitHexSprite.HexX, hexY);
                        if (distance < bestDistance)
                        {
                            result = combatMap.Combat.CombatData.GetObjects<TacticalBattleUnit>(objectIndex);
                            bestDistance = distance;
                        }
                    }
                }
            }

            return result;
        }

        TacticalBattleUnit? target;
        void ChooseTarget()
        {
            usedTargets = [];
            List<int> weights = [];
            int totalWeight = 0;
            int i2 = 0;
            CombatMap engineCombatMap = GetEngine().CombatMap;
            int last = engineCombatMap.Combat.CombatData.GetCount() - 1;
            for (; i2 <= last; i2 += 1)
            {
                if (engineCombatMap.Combat.CombatData.GetObjects(i2) is CombatUnit && engineCombatMap.Combat.CombatData.GetObjects(i2).GetEnabled() && engineCombatMap.Combat.CombatData.GetObjects(i2) != target)
                {
                    int hexY = engineCombatMap.Combat.CombatData.GetObjects<TacticalBattleUnit>(i2).UnitHexSprite.HexY;
                    int hexX = engineCombatMap.Combat.CombatData.GetObjects<TacticalBattleUnit>(i2).UnitHexSprite.HexX;
                    int distance = HexGeometry.DeltaHexToRadius(TargetX, TargetY, hexX, hexY);
                    if (distance < 13)
                    {
                        totalWeight += 13 - distance;
                        _ = usedTargets.Add(engineCombatMap.Combat.CombatData.GetObjects<TacticalBattleUnit>(i2));
                        weights.Add(13 - distance);
                    }
                }
            }

            if (target is not null)
            {
                _ = usedTargets.Add(target);
                weights.Add(totalWeight);
                totalWeight += totalWeight;
            }

            if (usedTargets.Count > 0)
            {
                i2 = GetEngine().StrategicMap.Random(totalWeight) - weights[0];
                int index = 0;
                while (index < usedTargets.Count - 1 && i2 > 0)
                {
                    index++;
                    i2 -= weights[index];
                }

                target = usedTargets[index];
            }

            usedTargets.Dispose();
        }

        if (_strikeIndex >= _strikeCount)
        {
            return;
        }

        // A failed aim has no cone. Creating the effect and then skipping the cone leaves a path
        // whose last index is -1. The strike advances once and no effect is created.
        if (_effectType == BattleEffectType.Breath)
        {
            int sourceY = _unit!.UnitHexSprite.HexY;
            int hexNumber = HexGeometry.DeltaHexToHexNumber(_unit!.UnitHexSprite.HexX, sourceY, TargetX, TargetY);
            if (TacticalTables.BreathAim(hexNumber) is not int)
            {
                _strikeIndex += 1;
                return;
            }
        }

        BattleEffectSprite effect = GetEngine().CombatMap.AddEffect(BattleEffectType.None);
        created?.Add(effect);
        DelphiList<RangedObstacle> obstacles = [];
        int x1;
        int y1;
        int x2;
        int y2;
        TacticalBattleUnitHexSprite? hexSprite;
        int i;
        Point3D point;
        switch (_effectType)
        {
            case BattleEffectType.Breath:
                int hexY = _unit!.UnitHexSprite.HexY;
                int deltaHexToHexNumber2 = HexGeometry.DeltaHexToHexNumber(_unit!.UnitHexSprite.HexX, hexY, TargetX, TargetY);
                if (TacticalTables.BreathAim(deltaHexToHexNumber2) is not int aim)
                {
                    break;
                }

                int unitHexY = _unit!.UnitHexSprite.HexY;
                HexGeometry.CenterHexNumberToHex(_unit!.UnitHexSprite.HexX, unitHexY, hexNumber: TacticalTables.BreathHexNumber[(aim * 12) - 3], ref j, ref k);
                int hexY2 = _unit!.UnitHexSprite.HexY;
                HexGeometry.HexToPixel(_unit!.UnitHexSprite.HexX, hexY2, out x1, out y1);
                HexGeometry.HexToPixel(j, k, out x2, out y2);
                float sweep = _strikeIndex;
                if ((double)sweep > 9)
                {
                    sweep = (float)((double)19 - sweep);
                }

                float baseAngle = y2 == y1 ? 0 : x2 == x1 ? (float)(Math.PI / 2) : (float)Math.Atan((double)Math.Abs(x2 - x1) / Math.Abs(y2 - y1));

                float angle;
                if (y2 == y1 || x2 == x1)
                {
                    double pi = Math.PI;
                    double mathPI = Math.PI;
                    angle = (float)((double)((double)((double)pi / 2) - baseAngle) + ((double)((double)((double)((double)sweep * 6) - 30) * mathPI) / 180));
                }
                else
                {
                    angle = (float)((double)baseAngle + ((double)((double)((double)((double)sweep * 6) - 30) * Math.PI) / 180));
                }

                float radius = (float)Math.Sqrt(((x2 - x1) * (x2 - x1)) + ((y2 - y1) * (y2 - y1)));
                deltaX = x2 >= x1 ? Round((double)Math.Sin(angle) * radius) - x2 + x1 : x1 - x2 - Round((double)Math.Sin(angle) * radius);

                deltaY = y2 >= y1 ? Round((double)Math.Cos(angle) * radius) - y2 + y1 : y1 - y2 - Round((double)Math.Cos(angle) * radius);

                int hexX = _unit!.UnitHexSprite.HexX;
                int hexY3 = _unit!.UnitHexSprite.HexY;
                Point3DList path19 = effect.Path;
                TacticalTables.MakeRangedPath(_unit!.Side, speed: 50, arc: 20, unusedHeight: 50, hexX, hexY3, j.TruncateToInt16(), k.TruncateToInt16(), deltaX.TruncateToInt16(), deltaY.TruncateToInt16(), includeUnits: false, path: path19, obstacles, engine: _unit!.GetEngine());
                effect.Path = path19;
                if (_strikeIndex < 12)
                {
                    int hexY4 = _unit!.UnitHexSprite.HexY;
                    int deltaHexToHexNumber3 = HexGeometry.DeltaHexToHexNumber(_unit!.UnitHexSprite.HexX, hexY4, TargetX, TargetY);
                    int hexY5 = _unit!.UnitHexSprite.HexY;
                    int targetX = effect.TargetX;
                    int targetY = effect.TargetY;
                    if (TacticalTables.BreathAim(deltaHexToHexNumber3) is int strikeAim)
                    {
                        HexGeometry.CenterHexNumberToHex(_unit!.UnitHexSprite.HexX, hexY5, hexNumber: TacticalTables.BreathHexNumber[(strikeAim * 12) + BreathHit[_strikeIndex] - 12], ref targetX, ref targetY);
                    }
                    effect.TargetX = targetX;
                    effect.TargetY = targetY;
                }

                break;
            case BattleEffectType.Touch:
            case BattleEffectType.Effect:
            case BattleEffectType.SacredWrath:
            case BattleEffectType.Geyser:
            case BattleEffectType.Cloud:
            case BattleEffectType.MindDecay:
            case BattleEffectType.ShockWave:
            case BattleEffectType.SacFlame:
                if (_effectType == BattleEffectType.SacredWrath)
                {
                    TargetX = 32;
                    TargetY = 29;
                }

                HexGeometry.HexToPixel(TargetX, TargetY, out x2, out y2);
                switch (_effectType)
                {
                    case BattleEffectType.Geyser:
                        GetEngine().CombatMap.CenterViewTo(TargetX, TargetY - 5, 0);
                        break;
                    case BattleEffectType.MindDecay:
                        effect.TargetX = TargetX;
                        effect.TargetY = TargetY;
                        GetEngine().CombatMap.CenterViewTo(TargetX + 1, TargetY - 4, 0);
                        break;
                    case BattleEffectType.ShockWave:
                        int hexY4 = _unit!.UnitHexSprite.HexY;
                        int unitHexX = _unit!.UnitHexSprite.HexX;
                        GetEngine().CombatMap.CenterViewTo(unitHexX, hexY4, 0);
                        break;
                    case BattleEffectType.SacFlame:
                        int hexY5 = _unit!.UnitHexSprite.HexY;
                        int hexX2 = _unit!.UnitHexSprite.HexX;
                        GetEngine().CombatMap.CenterViewTo(hexX2, hexY5 - 3, 0);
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
                    case BattleEffectType.ScreenNESW:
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
                    case BattleEffectType.SacredWrath:
                    case BattleEffectType.SWComet:
                    case BattleEffectType.Dispel:
                    case BattleEffectType.WallSmoke:
                    case BattleEffectType.Blood:
                    case BattleEffectType.AltArrow:
                    case BattleEffectType.Tremors:
                    case BattleEffectType.GeyserWater:
                    case BattleEffectType.HailImpact:
                    case BattleEffectType.Cloud:
                    case BattleEffectType.CloudPuff:
                    case BattleEffectType.HitGround:
                    case BattleEffectType.HitWater:
                    case BattleEffectType.HighPrayer:
                    case BattleEffectType.PrayerGlow:
                    case BattleEffectType.Resurrect:
                    case BattleEffectType.FrostBeam:
                    case BattleEffectType.Frost:
                    case BattleEffectType.DecayLeg:
                    case BattleEffectType.DecayComet:
                    case BattleEffectType.Winds:
                    case BattleEffectType.SacFire:
                    case BattleEffectType.BreathDam:
                    default:
                        GetEngine().CombatMap.CenterViewTo(TargetX, TargetY, 0);
                        break;
                }

                point = new Point3D
                {
                    X = x2 + 16,
                    Y = y2 + 16
                };
                effect.Path.Add(point);
                hexSprite = GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(TargetX, TargetY).FindOwnedChild<TacticalBattleUnitHexSprite>(TacticalBattleUnitHexSprite.ClassId);
                if (hexSprite is not null)
                {
                    effect.Target = hexSprite.Unit;
                }

                break;
            case BattleEffectType.Winds:
                HexGeometry.HexToPixel(TargetX, TargetY, out x2, out y2);
                point = new Point3D
                {
                    X = x2 + 16,
                    Y = y2 + 16
                };
                effect.Path.Add(point);
                hexSprite = GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(TargetX, TargetY).FindOwnedChild<TacticalBattleUnitHexSprite>(TacticalBattleUnitHexSprite.ClassId);
                if (hexSprite is not null)
                {
                    effect.Target = hexSprite.Unit;
                }

                i = GetEngine().StrategicMap.Random(37) + 1;
                bool found = false;
                while (!found)
                {
                    HexGeometry.CenterHexNumberToHex(TargetX, TargetY, hexNumber: i, ref j, ref k);
                    bool isFreeHex = j is > 5 and < 60 && k is > 5 and < 53 && GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(j, k).FindOwnedChild(TacticalBattleUnitHexSprite.ClassId) is null;
                    if (isFreeHex)
                    {
                        CombatMap getFieldCombatMap = GetEngine().CombatMap;
                        bool hasMatchingOverlay = getFieldCombatMap.MapContainer.MapLevels[0].GetField(j, k).OverlayType != OverlayType.Obstacle;
                        if (!hasMatchingOverlay)
                        {
                            MapField landingField = getFieldCombatMap.MapContainer.MapLevels[0].GetField(j, k);
                            MapField targetField = getFieldCombatMap.MapContainer.MapLevels[0].GetField(TargetX, TargetY);
                            hasMatchingOverlay = landingField.OverlayType == targetField.OverlayType;
                        }

                        isFreeHex = hasMatchingOverlay;
                    }

                    bool isUsableTerrain = isFreeHex && GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(j, k).TerrainNumber != TerrainType.Border.ToOriginal() && GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(j, k).TerrainNumber != TerrainType.Earth.ToOriginal();
                    if (isUsableTerrain)
                    {
                        CombatMap mapContainerCombatMap = GetEngine().CombatMap;
                        bool hasMatchingTerrain = mapContainerCombatMap.MapContainer.MapLevels[0].GetField(j, k).TerrainNumber is not (sbyte)TerrainType.Water and not (sbyte)TerrainType.UndergroundWater and not (sbyte)TerrainType.Lava;
                        if (!hasMatchingTerrain)
                        {
                            MapField landingField = mapContainerCombatMap.MapContainer.MapLevels[0].GetField(j, k);
                            MapField targetField = mapContainerCombatMap.MapContainer.MapLevels[0].GetField(TargetX, TargetY);
                            hasMatchingTerrain = landingField.TerrainNumber == targetField.TerrainNumber;
                        }

                        isUsableTerrain = hasMatchingTerrain;
                    }

                    if (isUsableTerrain)
                    {
                        found = true;
                    }
                    else
                    {
                        TacticalArithmetic.AddTo(ref i, amount: 1, procedure: "TCAbRangedTE.NextStrike");
                    }
                }

                HexGeometry.HexToPixel(j, k, out deltaX, out deltaY);
                GetEngine().CombatMap.CenterViewTo(TargetX, TargetY, 0);
                {
                    i = 0;
                    for (; i <= 29; i += 1)
                    {
                        Point3D pathPoint = new();
                        effect.Path.Add(pathPoint);
                        Point3D? pathX = effect.Path[0];
                        int random = GetEngine().Random.Next(30);
                        int count = effect.Path.Count;
                        Point3DList path20 = effect.Path;
                        path20[count - 1].X = pathX.X + random - 15;
                        effect.Path = path20;
                        Point3D? pathY = effect.Path[0];
                        int random2 = GetEngine().Random.Next(30);
                        int pathCount = effect.Path.Count;
                        Point3DList path21 = effect.Path;
                        path21[pathCount - 1].Y = pathY.Y + random2 - 15;
                        effect.Path = path21;
                    }
                }

                j = GetEngine().Random.Next(300);
                k = GetEngine().Random.Next(300);
                int count2 = effect.Path.Count;
                Point3D? path = effect.Path[count2 - 1];
                int count3 = effect.Path.Count;
                Point3D? pathZ = effect.Path[count3 - 1];
                int count4 = effect.Path.Count;
                Point3D? path2 = effect.Path[count4 - 1];
                int count5 = effect.Path.Count;
                Point3D? path3 = effect.Path[count5 - 1];
                int count6 = effect.Path.Count;
                Point3D? path4 = effect.Path[count6 - 1];
                int count7 = effect.Path.Count;
                Point3DList path22 = effect.Path;
                EffectPaths.MakeArcPathXY(effect.Path[count7 - 1].X.TruncateToInt16(), (path2.Y - path3.Z).TruncateToInt16(), (path4.X + j - 150).TruncateToInt16(), (path.Y - pathZ.Z + k - 150).TruncateToInt16(), stepSize: (((Math.Abs(j - 150) + Math.Abs(k - 150)) / 50) + 2).TruncateToInt16(), height: 100, list: path22);
                effect.Path = path22;
                effect.TargetX = effect.Path.Count;
                j = GetEngine().Random.Next(200);
                k = GetEngine().Random.Next(200);
                int count8 = effect.Path.Count;
                Point3D? path5 = effect.Path[count8 - 1];
                int count9 = effect.Path.Count;
                Point3D? path6 = effect.Path[count9 - 1];
                int count10 = effect.Path.Count;
                Point3D? path7 = effect.Path[count10 - 1];
                int count11 = effect.Path.Count;
                Point3D? path8 = effect.Path[count11 - 1];
                int count12 = effect.Path.Count;
                Point3D? path9 = effect.Path[count12 - 1];
                int count13 = effect.Path.Count;
                Point3DList path23 = effect.Path;
                EffectPaths.MakeArcPathXY(effect.Path[count13 - 1].X.TruncateToInt16(), (path7.Y - path8.Z).TruncateToInt16(), (path9.X + j - 100).TruncateToInt16(), (path5.Y - path6.Z + k - 100).TruncateToInt16(), stepSize: (((Math.Abs(j - 100) + Math.Abs(k - 100)) / 50) + 3).TruncateToInt16(), height: 100, list: path23);
                effect.Path = path23;
                effect.TargetY = effect.Path.Count;
                int count14 = effect.Path.Count;
                Point3D? lastPointForY = effect.Path[count14 - 1];
                int count15 = effect.Path.Count;
                Point3D? lastPointForZ = effect.Path[count15 - 1];
                int count16 = effect.Path.Count;
                Point3D? path10 = effect.Path[count16 - 1];
                int count17 = effect.Path.Count;
                Point3D? path11 = effect.Path[count17 - 1];
                int count18 = effect.Path.Count;
                Point3D? path12 = effect.Path[count18 - 1];
                int count19 = effect.Path.Count;
                Point3DList path24 = effect.Path;
                EffectPaths.MakeArcPathXY(effect.Path[count19 - 1].X.TruncateToInt16(), (path11.Y - path12.Z).TruncateToInt16(), (deltaX + 16).TruncateToInt16(), (deltaY + 16).TruncateToInt16(), stepSize: (((Math.Abs(lastPointForY.Y - lastPointForZ.Z - deltaY) + Math.Abs(path10.X - deltaX)) / 50) + 4).TruncateToInt16(), height: 100, list: path24);
                effect.Path = path24;
                break;
            case BattleEffectType.ScreenNESW:
                point = new Point3D
                {
                    X = GetEngine().Random.Next(100) < 50 ? 0 : 1
                };

                effect.Path.Add(point);
                if (_strikeIndex == 9)
                {
                    effect.Target = _unit!;
                }

                break;
            case BattleEffectType.ScreenNS:
                i = SpellId switch
                {
                    Magic.Spells.SpellId.Values.Ooze => 19,
                    _ => 7,
                };
                HexGeometry.CenterHexNumberToHex(TargetX, TargetY, hexNumber: RandomHex[_strikeIndex % i], ref deltaX, ref deltaY);
                HexGeometry.HexToPixel(deltaX, deltaY, out x2, out y2);
                GetEngine().CombatMap.MakeVisible(deltaX, deltaY, 0, radius: 5);
                x1 = GetEngine().Random.Next(20) + 6;
                y1 = GetEngine().Random.Next(20) + 6;
                Point3DList path25 = effect.Path;
                EffectPaths.MakeLinePath(x2 + x1 - 100, y2 + y1 - 300, x2 + x1, y2 + y1, steps: 30, list: path25);
                effect.Path = path25;
                switch (SpellId)
                {
                    case Magic.Spells.SpellId.Values.Ooze:
                        effect.Target = null;
                        break;
                    default:
                        {
                            hexSprite = GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(deltaX, deltaY).FindOwnedChild<TacticalBattleUnitHexSprite>(TacticalBattleUnitHexSprite.ClassId);
                            if (hexSprite is not null)
                            {
                                effect.Target = hexSprite.Unit;
                            }
                        }

                        break;
                }

                break;
            case BattleEffectType.Chain:
                int hexY6 = _unit!.UnitHexSprite.HexY;
                HexGeometry.HexToPixel(_unit!.UnitHexSprite.HexX, hexY6, out x1, out y1);
                HexGeometry.HexToPixel(TargetX, TargetY, out x2, out y2);
                Point3DList path26 = effect.Path;
                EffectPaths.MakeLightningPath(x1 + 16, y1, x2 + 16, y2, list: path26, engine: GetEngine());
                effect.Path = path26;
                int count20 = effect.Path.Count;
                Point3DList path27 = effect.Path;
                path27[count20 - 1].Z = 16;
                effect.Path = path27;
                i = 3;
                usedTargets = [];
                _ = usedTargets.Add(_unit!);
                hexSprite = GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(TargetX, TargetY).FindOwnedChild<TacticalBattleUnitHexSprite>(TacticalBattleUnitHexSprite.ClassId);
                if (hexSprite is not null)
                {
                    _ = usedTargets.Add(hexSprite.Unit);
                }

                target = FindTarget(TargetX, TargetY);
                while (target is not null && i > 0)
                {
                    _ = usedTargets.Add(target);
                    x1 = x2 + 16;
                    y1 = y2 + 16;
                    int hexY4 = target.UnitHexSprite.HexY;
                    HexGeometry.HexToPixel(target.UnitHexSprite.HexX, hexY4, out x2, out y2);
                    Point3DList path28 = effect.Path;
                    EffectPaths.MakeLightningPath(x1, y1, x2 + 16, y2, list: path28, engine: GetEngine());
                    effect.Path = path28;
                    i -= 1;
                    int hexY5 = target.UnitHexSprite.HexY;
                    target = FindTarget(target.UnitHexSprite.HexX, hexY5);
                }

                usedTargets.Dispose();
                break;
            case BattleEffectType.Swarm:
                int hexY7 = _unit!.UnitHexSprite.HexY;
                HexGeometry.HexToPixel(_unit!.UnitHexSprite.HexX, hexY7, out x1, out y1);
                int random3 = GetEngine().Random.Next(360);
                int random4 = GetEngine().Random.Next(20);
                int random5 = GetEngine().Random.Next(20);
                int random6 = GetEngine().Random.Next(2);
                int random7 = GetEngine().Random.Next(90);
                int random8 = GetEngine().Random.Next(5);
                Point3DList path29 = effect.Path;
                EffectPaths.MakeSwarmPath(GetEngine().Random.Next(10) + 10, radius: random8 + 20, phase: random7, angle: random3, random4 + x1 + 6, random5 + y1 - 10, direction: (SwarmDirection)random6, list: path29);
                effect.Path = path29;
                k = effect.Path.Count - 1;
                {
                    i = 0;
                    for (; i <= 2; i += 1)
                    {
                        j = 0;
                        int last = k;
                        for (; j <= last; j += 1)
                        {
                            point = new Point3D
                            {
                                X = effect.Path[j].X,
                                Y = effect.Path[j].Y
                            };
                            effect.Path.Add(point);
                        }
                    }
                }

                HexGeometry.HexToPixel(TargetX, TargetY, out x2, out y2);
                int count21 = effect.Path.Count;
                Point3D? path13 = effect.Path[count21 - 1];
                int count22 = effect.Path.Count;
                Point3DList path30 = effect.Path;
                EffectPaths.MakeLinePath(effect.Path[count22 - 1].X, path13.Y, x2 + 16, y2, steps: 15, list: path30);
                effect.Path = path30;
                Point3DList swarmPath = new();
                int random9 = GetEngine().Random.Next(360);
                int count23 = effect.Path.Count;
                Point3D? path14 = effect.Path[count23 - 1];
                int count24 = effect.Path.Count;
                Point3D? path15 = effect.Path[count24 - 1];
                int random10 = GetEngine().Random.Next(2);
                int random11 = GetEngine().Random.Next(90);
                int random12 = GetEngine().Random.Next(5);
                EffectPaths.MakeSwarmPath(GetEngine().Random.Next(10) + 10, radius: random12 + 20, phase: random11, angle: random9, path14.X, path15.Y, direction: (SwarmDirection)random10, list: swarmPath);
                Point3D? swarmStartForY = swarmPath[0];
                int count25 = effect.Path.Count;
                Point3D? path16 = effect.Path[count25 - 1];
                int count26 = effect.Path.Count;
                Point3D? path17 = effect.Path[count26 - 1];
                Point3D? swarmStartForX = swarmPath[0];
                Point3DList path31 = effect.Path;
                EffectPaths.MakeLinePath(path17.X, path16.Y, swarmStartForX.X, swarmStartForY.Y, steps: 5, list: path31);
                effect.Path = path31;
                {
                    i = 0;
                    int last = swarmPath.Count - 1;
                    for (; i <= last; i += 1)
                    {
                        // { Original shares the points, then frees Path. }
                        Point3D? path18 = swarmPath[i];
                        effect.Path.Add(path18);
                    }
                }

                k = swarmPath.Count - 1;
                {
                    i = 0;
                    for (; i <= 2; i += 1)
                    {
                        j = 0;
                        int last = k;
                        for (; j <= last; j += 1)
                        {
                            point = new Point3D
                            {
                                X = swarmPath[j].X,
                                Y = swarmPath[j].Y
                            };
                            effect.Path.Add(point);
                        }
                    }
                }
                break;
            case BattleEffectType.ScreenSwarm:
                hexSprite = GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(TargetX, TargetY).FindOwnedChild<TacticalBattleUnitHexSprite>(TacticalBattleUnitHexSprite.ClassId);
                target = hexSprite?.UnitOrNull;

                deltaX = TargetX;
                deltaY = TargetY;
                ChooseTarget();
                if (target is not null)
                {
                    deltaX = target.UnitHexSprite.HexX;
                    deltaY = target.UnitHexSprite.HexY;
                }

                effect.Target = target;
                HexGeometry.HexToPixel(deltaX, deltaY, out x2, out y2);
                if (_strikeIndex == 0)
                {
                    GetEngine().CombatMap.CenterViewTo(TargetX, TargetY, 0);
                }

                point = new Point3D
                {
                    X = x2,
                    Y = y2
                };
                effect.Path.Add(point);
                int random13 = GetEngine().Random.Next(360);
                int random14 = GetEngine().Random.Next(20);
                int random15 = GetEngine().Random.Next(20);
                int random16 = GetEngine().Random.Next(2);
                int random17 = GetEngine().Random.Next(90);
                int random18 = GetEngine().Random.Next(10);
                Point3DList path32 = effect.Path;
                EffectPaths.MakeSwarmPath(GetEngine().Random.Next(10) + 10, radius: random18 + 25, phase: random17, angle: random13, random14, random15 - 10, direction: (SwarmDirection)random16, list: path32);
                effect.Path = path32;
                k = effect.Path.Count - 1;
                {
                    i = 0;
                    for (; i <= 4; i += 1)
                    {
                        j = 1;
                        int last = k;
                        for (; j <= last; j += 1)
                        {
                            point = new Point3D
                            {
                                X = effect.Path[j].X,
                                Y = effect.Path[j].Y
                            };
                            effect.Path.Add(point);
                        }
                    }
                }

                {
                    i = 0;
                    for (; i <= 49; i += 1)
                    {
                        Point3DList path33 = effect.Path;
                        path33[i + 1].Z = 100 - (i * 2);
                        effect.Path = path33;
                    }
                }

                break;
            case BattleEffectType.FrostBeam:
                HexGeometry.HexToPixel(TargetX, TargetY, out x2, out y2);
                effect.TargetX = TargetX;
                effect.TargetY = TargetY;
                GetEngine().CombatMap.CenterViewTo(TargetX - 3, TargetY - 3, 0);
                Point3DList path34 = effect.Path;
                EffectPaths.MakeArcPathXY((x2 - 200).TruncateToInt16(), (y2 - 200).TruncateToInt16(), (x2 + 16).TruncateToInt16(), (y2 + 16).TruncateToInt16(), stepSize: 5, height: 100, list: path34);
                effect.Path = path34;
                break;
            case BattleEffectType.Ray:
                GetEngine().CombatMap.MakeVisible(TargetX - 3, TargetY - 3, 0, radius: 3);
                int hexX3 = _unit!.UnitHexSprite.HexX;
                int hexY8 = _unit!.UnitHexSprite.HexY;
                Point3DList path35 = effect.Path;
                TacticalTables.MakeRangedPath(_unit!.Side, speed: 10, arc: 0, unusedHeight: 50, hexX3, hexY8, TargetX.TruncateToInt16(), TargetY.TruncateToInt16(), 0, 0, includeUnits: true, path: path35, obstacles, engine: _unit!.GetEngine());
                effect.Path = path35;
                break;
            case BattleEffectType.None:
            case BattleEffectType.Arrow:
            case BattleEffectType.Rock:
            case BattleEffectType.Comet:
            case BattleEffectType.CometBall:
            case BattleEffectType.FBExplosion:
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
            case BattleEffectType.Tremors:
            case BattleEffectType.GeyserWater:
            case BattleEffectType.HailImpact:
            case BattleEffectType.CloudPuff:
            case BattleEffectType.HitGround:
            case BattleEffectType.HitWater:
            case BattleEffectType.HighPrayer:
            case BattleEffectType.PrayerGlow:
            case BattleEffectType.Resurrect:
            case BattleEffectType.Frost:
            case BattleEffectType.DecayLeg:
            case BattleEffectType.DecayComet:
            case BattleEffectType.SacFire:
            case BattleEffectType.BreathDam:
            default:
                int hexX4 = _unit!.UnitHexSprite.HexX;
                int hexY9 = _unit!.UnitHexSprite.HexY;
                Point3DList path36 = effect.Path;
                TacticalTables.MakeAbilityPath(_unit!.Side, ability: AbilityId, spell: Magic.Spells.SpellId.FromRawOrNull(SpellId), hexX4, hexY9, TargetX.TruncateToInt16(), TargetY.TruncateToInt16(), path: path36, obstacles, engine: _unit!.GetEngine());
                effect.Path = path36;
                break;
        }

        effect.AbilityIndex = Magic.Abilities.AbilityId.FromInt32(AbilityIdExtensions.ToOriginal(AbilityId));
        effect.SpellIndex = SpellId;
        effect.EffectType = _effectType;
        switch (_effectType)
        {
            case BattleEffectType.Arrow:
            case BattleEffectType.Rock:
            case BattleEffectType.Comet:
            case BattleEffectType.Breath:
            case BattleEffectType.CometBall:
            case BattleEffectType.Ray:
            case BattleEffectType.Swarm:
            case BattleEffectType.AltArrow:
                hexSprite = GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(TargetX, TargetY).FindOwnedChild<TacticalBattleUnitHexSprite>(TacticalBattleUnitHexSprite.ClassId);
                if (hexSprite is not null)
                {
                    effect.Target = hexSprite.Unit;
                }

                i = 0;
                while (i < obstacles.Count)
                {
                    // The index is below the count, and the list holds no empty slot.
                    RangedObstacle obstacle = obstacles[i]!;
                    if (GetEngine().StrategicMap.Random(100) < obstacle.Chance)
                    {
                        Point3D? path = effect.Path[obstacle.PathIndex];
                        HexGeometry.PixelToHex(effect.Path[obstacle.PathIndex].X, vertical: path.Y, out j, out k);
                        HexSprite? hitObject = effect.EffectType == BattleEffectType.Breath
                            ? null
                            : GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(j, k).FindOwnedChild<HexSprite>(TacticalBattleUnitHexSprite.ClassId);

                        hitObject ??= GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(j, k).FindOwnedChild<HexSprite>(World.Hexes.CombatTerrain.ClassId);

                        hitObject ??= GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(j, k).FindOwnedChild<HexSprite>(World.Terrain.CityWall.ClassId);

                        hitObject ??= GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(j, k).FindOwnedChild<HexSprite>(2_229_510);

                        if (hitObject is not null || GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(j, k).TerrainNumber == TerrainType.Border.ToOriginal() || GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(j, k).TerrainNumber == TerrainType.Earth.ToOriginal() || GetEngine().CombatMap.MapContainer.MapLevels[0].GetField(j, k).OverlayType == OverlayType.Obstacle)
                        {
                            j = obstacle.PathIndex + 1;
                            int last = effect.Path.Count - 1;
                            for (; j <= last; j += 1)
                            {
                                int count = effect.Path.Count;
                                effect.Path.Delete(count - 1);
                            }

                            if (hitObject is TacticalBattleUnitHexSprite unitHexSprite)
                            {
                                effect.Target = unitHexSprite.Unit;
                            }
                            else
                            {
                                effect.Target = null;
                                if (effect.EffectType == BattleEffectType.Breath)
                                {
                                    effect.TargetX = 0;
                                }
                            }

                            i = obstacles.Count;
                        }
                    }

                    i += 1;
                }

                break;
            case BattleEffectType.None:
            case BattleEffectType.Touch:
            case BattleEffectType.Effect:
            case BattleEffectType.FBExplosion:
            case BattleEffectType.ScreenNESW:
            case BattleEffectType.ScreenNS:
            case BattleEffectType.Chain:
            case BattleEffectType.ScreenSwarm:
            case BattleEffectType.SFOverlay:
            case BattleEffectType.DamLightning:
            case BattleEffectType.DamFire:
            case BattleEffectType.DamPoison:
            case BattleEffectType.DamMagic:
            case BattleEffectType.DamHoly:
            case BattleEffectType.DamDeath:
            case BattleEffectType.DamCold:
            case BattleEffectType.SacredWrath:
            case BattleEffectType.SWComet:
            case BattleEffectType.Dispel:
            case BattleEffectType.WallSmoke:
            case BattleEffectType.Blood:
            case BattleEffectType.Tremors:
            case BattleEffectType.Geyser:
            case BattleEffectType.GeyserWater:
            case BattleEffectType.HailImpact:
            case BattleEffectType.Cloud:
            case BattleEffectType.CloudPuff:
            case BattleEffectType.HitGround:
            case BattleEffectType.HitWater:
            case BattleEffectType.HighPrayer:
            case BattleEffectType.PrayerGlow:
            case BattleEffectType.Resurrect:
            case BattleEffectType.FrostBeam:
            case BattleEffectType.Frost:
            case BattleEffectType.MindDecay:
            case BattleEffectType.DecayLeg:
            case BattleEffectType.ShockWave:
            case BattleEffectType.DecayComet:
            case BattleEffectType.SacFlame:
            case BattleEffectType.Winds:
            case BattleEffectType.SacFire:
            case BattleEffectType.BreathDam:
            default:
                break;
        }

        if (_effectType == BattleEffectType.Breath)
        {
            effect.Target = null;
        }
        else
        {
            switch (AbilityIdExtensions.ToOriginal(AbilityId))
            {
                case Magic.Abilities.AbilityId.Values.CallFlames:
                    effect.Target = null;
                    break;
                case Magic.Abilities.AbilityId.Values.SpellCasting:
                    switch (SpellId)
                    {
                        case Magic.Spells.SpellId.Values.DiseaseCloud:
                        case Magic.Spells.SpellId.Values.ChainLightning:
                        case Magic.Spells.SpellId.Values.CallFlames:
                        case Magic.Spells.SpellId.Values.GreatHail:
                        case Magic.Spells.SpellId.Values.Fireball:
                        case Magic.Spells.SpellId.Values.ShockWave:
                        case Magic.Spells.SpellId.Values.RecallSpirits:
                        case Magic.Spells.SpellId.Values.AnimateDead:
                            effect.Target = null;
                            break;
                        case Magic.Spells.SpellId.Values.HighPrayer:
                        case Magic.Spells.SpellId.Values.MindDecay:
                        case Magic.Spells.SpellId.Values.FrostBeam:
                        case Magic.Spells.SpellId.Values.SacrificialFlame:
                            effect.Target = _unit!;
                            break;
                        case Magic.Spells.SpellId.Values.Swarm:
                            if (GetEngine().StrategicMap.Random(100) < 75)
                            {
                                effect.Target = null;
                            }

                            break;
                        case Magic.Spells.SpellId.Values.SolarFlare:
                            BattleEffectSprite extraEffect = GetEngine().CombatMap.AddEffect(BattleEffectType.SFOverlay);
                            created?.Add(extraEffect);
                            int hexY = _unit!.UnitHexSprite.HexY;
                            HexGeometry.HexToPixel(_unit!.UnitHexSprite.HexX, hexY, out x1, out y1);
                            while (extraEffect.Path.Count < effect.Path.Count)
                            {
                                point = new Point3D
                                {
                                    X = x1 + 16,
                                    Y = y1
                                };
                                extraEffect.Path.Add(point);
                            }

                            extraEffect.AbilityIndex = Magic.Abilities.AbilityId.FromInt32(AbilityIdExtensions.ToOriginal(AbilityId));
                            extraEffect.SpellIndex = SpellId;
                            break;
                        default:
                            break;
                    }

                    break;
                default:
                    break;
            }
        }

        int hexY10 = _unit!.UnitHexSprite.HexY;
        int hexX5 = _unit!.UnitHexSprite.HexX;
        effect.Variant = GetRangedDirectionIndex(TargetX - hexX5, TargetY - hexY10);
        if (_strikeIndex == 0)
        {
            switch (_effectType)
            {
                case BattleEffectType.Arrow:
                case BattleEffectType.Rock:
                case BattleEffectType.Comet:
                case BattleEffectType.Breath:
                case BattleEffectType.CometBall:
                case BattleEffectType.Effect:
                case BattleEffectType.Ray:
                case BattleEffectType.Chain:
                case BattleEffectType.Swarm:
                case BattleEffectType.ScreenSwarm:
                case BattleEffectType.SFOverlay:
                case BattleEffectType.Dispel:
                case BattleEffectType.AltArrow:
                case BattleEffectType.Geyser:
                case BattleEffectType.FrostBeam:
                    switch (effect.Variant)
                    {
                        case 0:
                        case 1:
                        case 23:
                            _unit!.UnitHexSprite.SetDirection(1);
                            break;
                        case >= 2 and <= 6:
                            _unit!.UnitHexSprite.SetDirection(2);
                            break;
                        case >= 7 and <= 10:
                            _unit!.UnitHexSprite.SetDirection(3);
                            break;
                        case >= 11 and <= 13:
                            _unit!.UnitHexSprite.SetDirection(4);
                            break;
                        case >= 14 and <= 17:
                            _unit!.UnitHexSprite.SetDirection(5);
                            break;
                        case >= 18 and <= 22:
                            _unit!.UnitHexSprite.SetDirection(6);
                            break;
                        default:
                            break;
                    }

                    break;
                case BattleEffectType.None:
                case BattleEffectType.Touch:
                case BattleEffectType.FBExplosion:
                case BattleEffectType.ScreenNESW:
                case BattleEffectType.ScreenNS:
                case BattleEffectType.DamLightning:
                case BattleEffectType.DamFire:
                case BattleEffectType.DamPoison:
                case BattleEffectType.DamMagic:
                case BattleEffectType.DamHoly:
                case BattleEffectType.DamDeath:
                case BattleEffectType.DamCold:
                case BattleEffectType.SacredWrath:
                case BattleEffectType.SWComet:
                case BattleEffectType.WallSmoke:
                case BattleEffectType.Blood:
                case BattleEffectType.Tremors:
                case BattleEffectType.GeyserWater:
                case BattleEffectType.HailImpact:
                case BattleEffectType.Cloud:
                case BattleEffectType.CloudPuff:
                case BattleEffectType.HitGround:
                case BattleEffectType.HitWater:
                case BattleEffectType.HighPrayer:
                case BattleEffectType.PrayerGlow:
                case BattleEffectType.Resurrect:
                case BattleEffectType.Frost:
                case BattleEffectType.MindDecay:
                case BattleEffectType.DecayLeg:
                case BattleEffectType.ShockWave:
                case BattleEffectType.DecayComet:
                case BattleEffectType.SacFlame:
                case BattleEffectType.Winds:
                case BattleEffectType.SacFire:
                case BattleEffectType.BreathDam:
                default:
                    break;
            }
        }

        if (_effectType is BattleEffectType.Rock or BattleEffectType.Comet or BattleEffectType.Breath or BattleEffectType.CometBall or BattleEffectType.ScreenNS)
        {
            effect.Variant = 0;
        }

        if (_effectType == BattleEffectType.Breath && _strikeIndex == 0)
        {
            _unit!.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.BreathAttack);
        }
        else
        {
            if ((AbilityId != Magic.Abilities.AbilityId.SpellCasting && TacticalTables.AbilityTypes[AbilityIdExtensions.ToOriginal(AbilityId)] != BattleEffectType.Breath) || _strikeIndex == 0)
            {
                _unit!.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.Ability);
            }
        }

        i = 0;
        int limit = obstacles.Count - 1;
        for (; i <= limit; i += 1)
        {
            (obstacles[i] as IDisposable)?.Dispose();
        }
        _strikeIndex += 1;
    }

    private static ReadOnlySpan<int> RandomHex => [6, 0, 1, 3, 4, 5, 2, 18, 12, 7, 11, 10, 17, 15, 9, 16, 13, 8, 14];
    private static ReadOnlySpan<int> BreathHit => [0, 1, 4, 7, 8, 2, 5, 9, 10, 3, 6, 11];

    private static int GetRangedDirectionIndex(int deltaX, int deltaY)
    {
        int result;
        if (deltaX == 0)
        {
            result = 0;
        }
        else
        {
            int ratio = Math.Abs(deltaY * 100 / deltaX);
            result = ratio switch
            {
                >= 0 and <= 12 => 6,
                >= 13 and <= 40 => 5,
                >= 41 and <= 76 => 4,
                >= 77 and <= 129 => 3,
                >= 130 and <= 240 => 2,
                >= 241 and <= 759 => 1,
                _ => 0,
            };
        }

        if (deltaY > 0)
        {
            result = (12 - result).TruncateToUInt16();
        }

        return deltaX < 0 && result > 0 ? (24 - result).TruncateToUInt16() : result;
    }
}
