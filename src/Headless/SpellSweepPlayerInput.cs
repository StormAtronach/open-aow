using Aow.Game;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;

namespace Aow.Headless;

// Completes the choice the spell opens, using the spell's own valid bits, then releases the caster.
internal sealed class SpellSweepPlayerInput : IPlayerInput
{
    public string? LastRefusal { get; internal set; }

    // The last live hex of the caster. A death clears the location, and the next battle places the caster on this hex.
    public MapCoordinate CasterHome { get; internal set; } = MapCoordinate.None;

    public void ChooseSpellTargets(SpellCaster caster)
    {
        try
        {
            LastRefusal = null;
            switch (caster)
            {
                case UnitSpellCaster units:
                    ChooseUnits(units);
                    break;
                case DisjunctionSpellCaster disjunction:
                    ChooseDisjunction(disjunction);
                    break;
                case CosmagicSurgerySpellCaster surgery:
                    if (!surgery.Cast())
                    {
                        LastRefusal = "Cosmagic Surgery was refused";
                    }

                    break;
                default:
                    LastRefusal = $"no completion for {caster.GetType().Name}";
                    break;
            }
        }
        finally
        {
            _ = caster.Release();
        }
    }

    // A target click calls AbilityRangedTacticalBattle. That call builds CombatAbilityRangedTokenEvent and queues it.
    // The token starts the effect and builds the combat action when the effect reports Done.
    // SelectSpell queues ScreenNESW, SacredWrath, Tremors, HighPrayer and ShockWave at hex 0, 0 with no further click.
    // Dispel Magic draws StrategicMap.Random inside that token. Execution holds Synchronized, so the draw copies DefendersSeed.
    // Outside a token the same call returns 0 and logs the invalid use. This method does not draw it.
    public void ChooseCombatSpellTarget(CombatSpellCaster caster)
    {
        try
        {
            LastRefusal = null;
            GameEngine? engine = caster.GetEngine();
            StrategicMap? map = engine?.StrategicMap;
            UnitControl? units = map?.UnitControl;
            if (engine is null || map is null || units is null || map.Combat is not Battle battle)
            {
                LastRefusal = "the combat cast has no battle";
                return;
            }

            Troop? source = units.FindUnit(caster.CombatCasterSourceId);
            Spell? spell = engine.GamePack.SpellControl[caster.CombatCasterSpellId];
            if (source is null)
            {
                LastRefusal = "the combat cast has no source";
                return;
            }

            if (spell is null)
            {
                LastRefusal = "the combat cast has no spell";
                return;
            }

            CombatUnit? sourceUnit = FindCombatUnit(battle, troop: source);
            if (sourceUnit is not TacticalBattleUnit casterUnit || casterUnit.UnitHexSprite is not TacticalBattleUnitHexSprite casterSprite)
            {
                LastRefusal = "the caster has no combat hex";
                return;
            }

            int targetX = 0;
            int targetY = 0;
            // SelectSpell fires these five at hex 0, 0 and does not wait for a target click.
            // Ooze is a click on open ground. Every other combat spell clicks a living unit or a corpse.
            if (!FieldCast(spell))
            {
                if (spell.SpellId == SpellId.Ooze)
                {
                    if (!TryOpenGround(map, originX: casterSprite.HexX, originY: casterSprite.HexY, hexX: out targetX, hexY: out targetY))
                    {
                        LastRefusal = "Ooze has no open hex";
                        return;
                    }
                }
                else
                {
                    CombatObject? target = FindTarget(battle, source: sourceUnit, spell: spell);
                    if (target is null)
                    {
                        LastRefusal = spell is AnimateDead or RecallSpirit
                            ? "the fixture battle has no corpse"
                            : "no combat object passed the spell target check";
                        return;
                    }

                    if (!TryTargetHex(map, target: target, hexX: out targetX, hexY: out targetY))
                    {
                        LastRefusal = "the combat target has no hex";
                        return;
                    }
                }
            }

            casterSprite.SelectedAbility = AbilityIdExtensions.ToOriginal(AbilityId.SpellCasting);
            casterSprite.SelectedSpell = spell.SpellId.Value;
            if (!casterSprite.AbilityRangedTacticalBattle(targetX.TruncateToUInt16(), targetY.TruncateToUInt16()))
            {
                LastRefusal = "the ranged token was not queued";
            }
        }
        finally
        {
            _ = caster.Release();
        }
    }

    private void ChooseUnits(UnitSpellCaster units)
    {
        int valid = units.ValidSelection;
        int mask = 0;
        for (int bit = 0; valid != 0; bit++)
        {
            if ((valid & 1) != 0)
            {
                mask = 1 << bit;
                break;
            }

            valid >>>= 1;
        }

        if (mask == 0)
        {
            LastRefusal = "no unit passed the spell target check";
            return;
        }

        units.SetSelection(mask);
        if (!units.Cast())
        {
            LastRefusal = "the unit target choice was refused";
        }
    }

    private void ChooseDisjunction(DisjunctionSpellCaster disjunction)
    {
        GameEngine? engine = disjunction.GetEngine();
        StrategicMap? map = engine?.StrategicMap;
        UnitControl? units = map?.UnitControl;
        GlobalMagicControl? globals = map?.GlobalMagicControl;
        if (engine is null || map is null || units is null || globals is null)
        {
            LastRefusal = "disjunction has no caster";
            return;
        }

        Troop? source = units.FindUnit(disjunction.CasterSourceId);
        if (source is null)
        {
            LastRefusal = "disjunction has no caster";
            return;
        }

        string reason = "";
        GlobalEnchantment? enchantment = null;
        for (int i = 0; i < globals.Enchantments.Count; i++)
        {
            GlobalEnchantment candidate = globals.Enchantments.GetEnchantments(i);
            if (candidate.PlayerIndex != source.Player && candidate.VisibleForPlayer(source.Player) && candidate.CanDispel(source.Player, reason: ref reason))
            {
                enchantment = candidate;
                break;
            }
        }

        if (enchantment is null)
        {
            LastRefusal = "no foreign enchantment passed the disjunction check";
            return;
        }

        disjunction.SetEnchantmentId(enchantment.EnchantmentId);
        if (!disjunction.Cast())
        {
            LastRefusal = "disjunction was refused";
        }
    }

    private static CombatUnit? FindCombatUnit(Battle battle, Troop troop)
    {
        for (int i = 0; i < battle.CombatData.GetCount(); i++)
        {
            if (battle.CombatData.GetObjects(i) is CombatUnit unit && ReferenceEquals(unit.Troop, troop))
            {
                return unit;
            }
        }

        return null;
    }

    // A living unit still has its sprite. A destroyed unit keeps the hex on the corpse sprite.
    private static bool TryTargetHex(StrategicMap map, CombatObject target, out int hexX, out int hexY)
    {
        if (target is TacticalBattleUnit unit && unit.UnitHexSprite is { } sprite)
        {
            hexX = sprite.HexX;
            hexY = sprite.HexY;
            return true;
        }

        hexX = 0;
        hexY = 0;
        if (target is not TacticalBattleUnit corpseUnit || map.CombatMap is not CombatMap combatMap)
        {
            return false;
        }

        if (combatMap.MapContainer is not MapContainer container || container.LevelCount == 0)
        {
            return false;
        }

        MapLevel level = container.GetMapLevel(0);
        for (int y = 0; y < level.Height; y++)
        {
            for (int x = 0; x < level.Width; x++)
            {
                if (level.GetField(x, y: y).FindOwnedChild(TacticalBattleCorpseHexSprite.ClassId) is TacticalBattleCorpseHexSprite corpse
                    && ReferenceEquals(corpse.Unit, corpseUnit))
                {
                    hexX = corpse.HexX;
                    hexY = corpse.HexY;
                    return true;
                }
            }
        }

        return false;
    }

    // The click prefers a hex where Ooze can leave a sprite. A corpse hex is not open ground. Any other free hex is the fallback.
    private static bool TryOpenGround(StrategicMap map, int originX, int originY, out int hexX, out int hexY)
    {
        hexX = originX;
        hexY = originY;
        if (map.CombatMap is not CombatMap combatMap || combatMap.MapContainer is not MapContainer container || container.LevelCount == 0)
        {
            return false;
        }

        MapLevel level = container.GetMapLevel(0);
        int fallbackX = 0;
        int fallbackY = 0;
        bool fallback = false;
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, originX, originY, radius: 0);
        while (walk.Radius <= 3)
        {
            if (walk.HexNumber != 0
                && walk.X >= 0 && walk.Y >= 0
                && walk.X < level.Width && walk.Y < level.Height
                && level.GetField(walk.X, y: walk.Y).FindOwnedChild(TacticalBattleUnitHexSprite.ClassId) is null
                && level.GetField(walk.X, y: walk.Y).FindOwnedChild(TacticalBattleCorpseHexSprite.ClassId) is null)
            {
                if (!fallback)
                {
                    fallbackX = walk.X;
                    fallbackY = walk.Y;
                    fallback = true;
                }

                if (AcceptsOoze(level.GetField(walk.X, y: walk.Y)))
                {
                    hexX = walk.X;
                    hexY = walk.Y;
                    return true;
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        if (!fallback)
        {
            return false;
        }

        hexX = fallbackX;
        hexY = fallbackY;
        return true;
    }

    // CombatAbilityRangedTokenEvent places Ooze on the end hex unless the field is one of these.
    private static bool AcceptsOoze(MapField field)
    {
        sbyte terrain = field.TerrainNumber;
        OverlayType? overlay = field.OverlayType;
        return terrain != TerrainType.Water.ToOriginal()
            && terrain != TerrainType.UndergroundWater.ToOriginal()
            && overlay != OverlayType.Hill
            && overlay != OverlayType.Ooze
            && overlay != OverlayType.Obstacle
            && terrain != TerrainType.Lava.ToOriginal()
            && terrain != TerrainType.Border.ToOriginal()
            && terrain != TerrainType.Earth.ToOriginal();
    }

    // SelectSpell fires these effect types at hex 0, 0. Every other combat spell waits for the target click.
    private static bool FieldCast(Spell spell)
    {
        BattleEffectType effectType = TacticalTables.SpellTypes[spell.SpellId.Value];
        return effectType is BattleEffectType.ScreenNESW
            or BattleEffectType.SacredWrath
            or BattleEffectType.Tremors
            or BattleEffectType.HighPrayer
            or BattleEffectType.ShockWave;
    }

    // Range, wall and enabled follow the spell's combat info. A corpse spell asks for a destroyed unit.
    // A unit comes ahead of a wall. Tremors and Terror have no range limit, and the first object is often a wall.
    private static CombatObject? FindTarget(Battle battle, CombatUnit source, Spell spell)
    {
        SpellCombatInfo info = default;
        spell.GetCombatInfo(source: source.Troop, info: ref info);
        bool wantsCorpse = spell is AnimateDead or RecallSpirit;
        CombatObject? fallback = null;
        for (int i = 0; i < battle.CombatData.GetCount(); i++)
        {
            CombatObject candidate = battle.CombatData.GetObjects(i);
            if (!AcceptsTarget(candidate, source: source, spell: spell, battle: battle, info: info, wantsCorpse: wantsCorpse))
            {
                continue;
            }

            if (candidate is CombatUnit)
            {
                return candidate;
            }

            fallback ??= candidate;
        }

        return fallback;
    }

    private static bool AcceptsTarget(CombatObject candidate, CombatUnit source, Spell spell, Battle battle, SpellCombatInfo info, bool wantsCorpse)
    {
        if (ReferenceEquals(candidate, source) || !SideMatches(candidate, source: source, types: info.TargetTypes))
        {
            return false;
        }

        if (candidate is CombatUnit unit && spell is UnitSpell unitSpell && !unitSpell.ValidTargetUnit(source.Troop, target: unit.Troop))
        {
            return false;
        }

        bool destroyed = candidate.Status.Contains(CombatObjectStatuses.Destroyed);
        if (wantsCorpse)
        {
            if (!destroyed)
            {
                return false;
            }
        }
        else if (!candidate.GetEnabled())
        {
            return false;
        }

        return InCombatRange(source, candidate: candidate, range: info.Range) && WallAllows(battle, source: source, candidate: candidate, info: info);
    }

    // Range 0 draws no ranged path and range -1 covers the field. A positive range needs both hexes.
    private static bool InCombatRange(CombatUnit source, CombatObject candidate, int range)
        => range <= 0
            || (source is TacticalBattleUnit sourceUnit
                && sourceUnit.UnitHexSprite is { } sourceSprite
                && candidate is TacticalBattleUnit targetUnit
                && targetUnit.UnitHexSprite is { } targetSprite
                && HexGeometry.DeltaHexToRadius(sourceSprite.HexX, sourceY: sourceSprite.HexY, targetX: targetSprite.HexX, targetY: targetSprite.HexY) <= range);

    // CombatSpell.FastBattleGetDamageValues lets a walled target through when the range is the field or at least 8.
    private static bool WallAllows(Battle battle, CombatObject source, CombatObject candidate, SpellCombatInfo info)
    {
        WallSituation situation = battle.GetWallSituation(source, target: candidate);
        return situation == WallSituation.None || info.Range is -1 or >= 8;
    }

    private static bool SideMatches(CombatObject candidate, CombatUnit source, CombatTargetTypes types)
    {
        return types == CombatTargetTypes.None
            || (types.Contains(CombatTargetTypes.Friend) && candidate.Side == source.Side)
            || (types.Contains(CombatTargetTypes.Enemy) && candidate.Side != source.Side && candidate.Side != CombatSideIndex.Neutral);
    }
}
