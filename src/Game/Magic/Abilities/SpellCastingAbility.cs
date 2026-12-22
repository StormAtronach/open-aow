#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from AoWE.pas.
using Aow.Engine.Collections;
using Aow.Engine.Nodes;

using Aow.Game.Combat;

using Aow.Game.Magic.Spells;

using Aow.Game.Session;

namespace Aow.Game.Magic.Abilities;

public class SpellCastingAbility : MultiLevelAbility
{
    // AoWAb.PAS:4439
    public SpellCastingAbility(CustomNode owner, EngineObject holder) : base(owner, holder: holder, abilityId: AbilityId.SpellCasting)
    {
        AbilityName = AbilityRules.TranslateResourceString(GetEngine(), S: s_spellCastingText);
        AbilityType = AbilityType.Enhancement;
        MaxLevel = 5;
        // Level 0 has no cost. The first write grows the list and fills level 0 with 0, as TIntegerList.Put does.
        LevelCosts.SetGrowing(1, value: 20, fill: 0);
        LevelCosts.SetGrowing(2, value: 20, fill: 0);
        LevelCosts.SetGrowing(3, value: 20, fill: 0);
        LevelCosts.SetGrowing(4, value: 20, fill: 0);
        LevelCosts.SetGrowing(5, value: 20, fill: 0);
    }

    // AoWAb.PAS:4463
    public override AbilityControlTypes GetControlType(AbilityOwner owner) => AbilityControlTypes.Action | AbilityControlTypes.CombatAction;

    // AoWAb.PAS:4588
    public override void FastBattlePrefetchCombatCommands(FastBattleCommandList commands)
    {
        FastBattle combat = commands.Combat;
        CombatObject source = commands.Source;
        if (source is CombatUnit sourceUnit)
        {
            CombatPlayer players = combat.CombatData.Players.GetPlayers(source.CombatPlayer);
            if (GetEngine().StrategicMap.Players.GetPlayers(players.Player).PlayerType != PlayerType.Human || sourceUnit.Troop.GetCastingSpellId() is null)
            {
                CombatSideIndex side = source.Side;
                CombatSideIndex opponentSide = source.OpponentSide;
                if (combat.Sides[(int)side].Strength < combat.Sides[(int)opponentSide].Strength * 2 || source.HitPoints < 10 || (combat.CombatData.WallType != 0 && !combat.CombatData.WallBreached && CanCastBreachWallSpell(sourceUnit.Troop)))
                {
                    sbyte player = (sbyte)PlayerIdExtensions.ToOriginal(commands.Source.GetPlayer());
                    PlayerMagicControl magic = GetEngine().StrategicMap.Players.GetPlayers(player).MagicControl;
                    Spell spell;
                    if (!magic.GetCheatEnabled())
                    {
                        string error = "";
                        for (int i = magic.Spells.Count - 1; i >= 0; i--)
                        {
                            int item = magic.Spells[i];
                            spell = GetEngine().GamePack.SpellControl[SpellId.FromInt32(item)];
                            if (spell is not null && spell.SpellControlTypes.Contains(SpellControlTypes.Combat))
                            {
                                if (sourceUnit.Troop.CanCastSpellInstantly(spell.SpellId, mana: spell.BaseManaCost, reason: ref error))
                                {
                                    spell.FastBattlePrefetchCombatCommands(commands);
                                }
                            }
                        }
                    }
                    else
                    {
                        foreach (CatalogSlot<Spell?> spellRow in CatalogSequence.Forward(GetEngine().GamePack.SpellControl.RegisteredSpells))
                        {
                            int i = spellRow.Slot;
                            spell = GetEngine().GamePack.SpellControl[SpellId.FromInt32(i)];
                            if (spell is not null && spell.SpellControlTypes.Contains(SpellControlTypes.Combat))
                            {
                                spell.FastBattlePrefetchCombatCommands(commands);
                            }
                        }
                    }
                }
            }
        }
    }

    // AoWAb.PAS:4484
    // The command list stores every command as the base command. Spell casting runs a spell command.
    // Another command fails. Null stays null and the spell id read fails on it.
    public override bool FastBattleExecuteCombatCommand(FastBattleUnit source, FastBattleCommand command)
    {
        FastBattleSpellCommand spellCommand = (FastBattleSpellCommand)command;
        return GetEngine().GamePack.SpellControl[spellCommand.SpellId].FastBattleExecuteCombatCommand(source, command: spellCommand);
    }

    // AoWAb.PAS:4479
    public override bool CanActivate(AbilityOwner owner, ref string reason) => owner is Hero;

    // AoWAb.PAS:4465
    public override bool Expand(AbilityOwner owner)
    {
        bool result = base.Expand(owner);
        if (result)
        {
            if (owner is Troop troop && GetEngine()?.StrategicMap is not null)
            {
                GetEngine().StrategicMap.Players.GetPlayers(troop.Player).MagicControl.Update();
            }
        }

        return result;
    }

    // AoWAb.PAS:4472
    public override bool Remove(AbilityOwner owner)
    {
        bool result = base.Remove(owner);
        if (result)
        {
            // The removal runs for the owner's engine, and a guard on the global map tests that engine's map.
            if (owner is Troop troop && troop.GetEngine()?.StrategicMap is { } strategicMap)
            {
                strategicMap.Players.GetPlayers(troop.Player).MagicControl.Update();
            }
        }

        return result;
    }

    // AoWAb.PAS:4538
    public override void FastBattleGetDamageValues(CombatObject attacker, CombatObject defender, WallSituation wallSituation, ref AbilityDamageValues damageValues)
    {
        damageValues = default;
        if (attacker is CombatUnit attackerUnit)
        {
            sbyte player = (sbyte)PlayerIdExtensions.ToOriginal(attacker.GetPlayer());
            PlayerMagicControl magic = GetEngine().StrategicMap.Players.GetPlayers(player).MagicControl;
            Troop source = attackerUnit.Troop;
            AbilityDamageValues values = default;
            for (int i = magic.Spells.Count - 1; i >= 0; i--)
            {
                int item = magic.Spells[i];
                Spell spell = GetEngine().GamePack.SpellControl[SpellId.FromInt32(item)];
                if (spell is not null && spell.SpellControlTypes.Contains(SpellControlTypes.Combat) && source.GetCastingPointsMax() >= spell.BaseManaCost)
                {
                    spell.FastBattleGetDamageValues(attacker, target: defender, wallSituation, ref values);
                    if (damageValues.SourceDamage < values.SourceDamage)
                    {
                        damageValues = values;
                    }
                }
            }
        }
    }

    // AoWAb.PAS:4563
    public override void TacticalBattleGetDamageValues(CombatObject attacker, CombatObject defender, ref AbilityDamageValues damageValues)
    {
        damageValues = default;
        if (attacker is CombatUnit attackerUnit)
        {
            sbyte player = (sbyte)PlayerIdExtensions.ToOriginal(attacker.GetPlayer());
            PlayerMagicControl magic = GetEngine().StrategicMap.Players.GetPlayers(player).MagicControl;
            Troop source = attackerUnit.Troop;
            AbilityDamageValues values = default;
            for (int i = magic.Spells.Count - 1; i >= 0; i--)
            {
                int item = magic.Spells[i];
                Spell spell = GetEngine().GamePack.SpellControl[SpellId.FromInt32(item)];
                if (spell is not null && spell.SpellControlTypes.Contains(SpellControlTypes.Combat) && source.GetCastingPoints() >= spell.BaseManaCost)
                {
                    spell.FastBattleGetDamageValues(attacker, target: defender, wallSituation: WallSituation.None, ref values);
                    if (damageValues.SourceDamage < values.SourceDamage)
                    {
                        damageValues = values;
                    }
                }
            }
        }
    }

    // AoWAb.PAS:4452
    public override string GetLevelName(int level)
    {
        return level switch
        {
            0 => AbilityRules.TranslateResourceString(GetEngine(), S: s_spellCastingText),
            1 => $"{AbilityRules.TranslateResourceString(GetEngine(), S: s_spellCastingText)} I",
            2 => $"{AbilityRules.TranslateResourceString(GetEngine(), S: s_spellCastingText)} II",
            3 => $"{AbilityRules.TranslateResourceString(GetEngine(), S: s_spellCastingText)} III",
            4 => $"{AbilityRules.TranslateResourceString(GetEngine(), S: s_spellCastingText)} IV",
            5 => $"{AbilityRules.TranslateResourceString(GetEngine(), S: s_spellCastingText)} V",
            _ => "",
        };
    }

    // AoWAb.PAS:4488
    public bool CanCastBreachWallSpell(Troop troop)
    {
        bool result;
        if (troop is Hero hero)
        {
            PlayerMagicControl magic = GetEngine().StrategicMap.Players.GetPlayers(troop.Player).MagicControl;
            result = magic.GetCheatEnabled();
            int i = magic.Spells.Count;
            SpellCombatInfo info = default;
            string error = "";
            while (!result && i != 0)
            {
                i -= 1;
                int item = magic.Spells[i];
                Spell spell = GetEngine().GamePack.SpellControl[SpellId.FromInt32(item)];
                if (spell is not null && spell.SpellType == SpellType.Combat)
                {
                    spell.GetCombatInfo(troop, ref info);
                    bool condition = info.DamageTypes.Contains(DamageTypes.Wall);
                    if (condition)
                    {
                        condition = hero.CanCastCombatSpell(SpellId.FromInt32(magic.Spells[i]), reason: ref error);
                    }

                    result = condition;
                }
            }
        }
        else
        {
            return false;
        }

        return result;
    }

    // AoWAb.PAS:4515
    public bool AICanCastCombatSpell(CombatUnit source)
    {
        Troop troop = source.Troop;
        bool result = GetEngine().StrategicMap.Players.GetPlayers(troop.Player).PlayerType != PlayerType.Human || troop.GetCastingSpellId() is null;
        if (result)
        {
            CombatSideIndex side = source.Side;
            int sourceStrength = source.Combat.Sides[(int)side].Strength;
            if (sourceStrength <= 0)
            {
                sourceStrength = 0;
            }

            CombatSideIndex opponentSide = source.OpponentSide;
            int targetStrength = source.Combat.Sides[(int)opponentSide].Strength;
            if (targetStrength <= 0)
            {
                targetStrength = 0;
            }

            // { Original divides by zero when the opponent strength is zero. }
            float ratio = (float)((double)sourceStrength / targetStrength);
            return ((double)ratio < 1.5 && troop.GetCastingSpellId() is null) || (double)ratio < 1 || (double)((double)source.HitPoints * ratio) < 7;
        }

        return result;
    }

    private static readonly string s_spellCastingText = "Spell Casting";
}
