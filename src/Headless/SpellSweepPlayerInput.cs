using Aow.Game;
using Aow.Game.Combat;
using Aow.Game.Combat.Actions;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using static Aow.Rtl.DelphiRandom;

namespace Aow.Headless;

// Completes the choice the spell opens, using the spell's own valid bits, then releases the caster.
internal sealed class SpellSweepPlayerInput : IPlayerInput
{
    public string? LastRefusal { get; internal set; }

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

    // The 46 combat spells go through this direct action and not through the ranged token CombatAbilityRangedTokenEvent.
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
            if (sourceUnit is null)
            {
                LastRefusal = "the caster has no combat unit";
                return;
            }

            CombatObject? target = FindTarget(battle, source: sourceUnit, spell: spell);
            if (target is null)
            {
                LastRefusal = spell is AnimateDead or RecallSpirit
                    ? "the fixture battle has no corpse"
                    : "no combat object passed the spell target check";
                return;
            }

            // ExecuteDamageRole returns the full damage when Random(20) is 18 or 19. Seed 29 is that roll.
            // HitRole hits when Random(100) is under the clamped chance. Seed 0 draws 0, and 0 is under that chance.
            // Mind Decay, Slow, Entangle and Terror use HitRole. The draw is forced here, so it does not follow earlier casts.
            // Dispel Magic draws StrategicMap.Random inside Generate. That call copies DefendersSeed onto RandSeed.
            // Seed 0 draws 0, and a dispel chance is at least 10, so the enchantment comes off.
            // Both seeds are put back before the action runs, so later casts keep the game's stream.
            // A missed roll writes no hit points, and the digest then reads the cast as a spell that changed nothing.
            // The restore sits in finally, so a throw inside CreateCombatAction puts both saved seeds back too.
            CombatAction? action;
            int savedSeed = RandSeed;
            int savedDefendersSeed = map.DefendersSeed;
            try
            {
                if (spell is Terror or MindDecay or Slow or Entangle)
                {
                    RandSeed = 0;
                }
                else if (UsesDamageRoll(spell))
                {
                    RandSeed = 29;
                }

                if (spell is DispelMagic)
                {
                    map.DefendersSeed = 0;
                }

                action = spell.CreateCombatAction(sourceUnit, target: target, chargeMana: true);
            }
            finally
            {
                RandSeed = savedSeed;
                map.DefendersSeed = savedDefendersSeed;
            }

            if (action is null)
            {
                LastRefusal = "the spell builds no combat action";
                return;
            }

            try
            {
                battle.ExecuteCombatAction(action);
            }
            finally
            {
                _ = action.Release();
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

    // A damage roll is Random(20) inside ExecuteDamageRole. These spells resolve a hit chance or no roll at all.
    private static bool UsesDamageRoll(Spell spell)
        => spell is CombatSpell and not (Slow or Entangle or MindDecay or Terror or HighPrayer or AnimateDead or RecallSpirit);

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
                && HexGeometry.DeltaHexToRadius(sourceSprite.HexX, y1: sourceSprite.HexY, x2: targetSprite.HexX, y2: targetSprite.HexY) <= range);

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
