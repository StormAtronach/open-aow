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
    public SpellCastingAbility(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, abilityId: AbilityId.SpellCasting)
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
            CombatPlayer combatPlayer = combat.CombatData.Players.GetPlayers(source.CombatPlayer);
            if (GetEngine().StrategicMap.Players.GetPlayers(combatPlayer.Player).PlayerType != PlayerType.Human || sourceUnit.Troop.GetCastingSpellId() is null)
            {
                CombatSideIndex side = source.Side;
                CombatSideIndex opponentSide = source.OpponentSide;
                if (combat.Sides[(int)side].Strength < combat.Sides[(int)opponentSide].Strength * 2 || source.HitPoints < 10 || (combat.CombatData.WallType != 0 && !combat.CombatData.WallBreached && CanCastBreachWallSpell(sourceUnit.Troop)))
                {
                    sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(commands.Source.GetPlayer());
                    PlayerMagicControl magic = GetEngine().StrategicMap.Players.GetPlayers(playerNumber).MagicControl;
                    Spell? spell;
                    if (!magic.GetCheatEnabled())
                    {
                        string error = "";
                        for (int i = magic.Spells.Count - 1; i >= 0; i--)
                        {
                            int spellId = magic.Spells[i];
                            spell = GetEngine().GamePack.SpellControl.FindSpell(SpellId.FromInt32(spellId));
                            if (spell is not null && spell.SpellControlTypes.Contains(SpellControlTypes.Combat))
                            {
                                if (sourceUnit.Troop.CanCastSpellInstantly(spell.SpellId, mana: spell.GetCastingManaWithOriginalSlip(), reason: ref error))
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
                            int spellId = spellRow.Slot;
                            spell = GetEngine().GamePack.SpellControl.FindSpell(SpellId.FromInt32(spellId));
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
            if (owner is Troop troop && FindEngine()?.StrategicMapOrNull is not null)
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
            if (owner is Troop troop && troop.FindEngine()?.StrategicMapOrNull is { } strategicMap)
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
            sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(attacker.GetPlayer());
            PlayerMagicControl magic = GetEngine().StrategicMap.Players.GetPlayers(playerNumber).MagicControl;
            Troop source = attackerUnit.Troop;
            AbilityDamageValues spellDamageValues = default;
            for (int i = magic.Spells.Count - 1; i >= 0; i--)
            {
                int spellId = magic.Spells[i];
                Spell? spell = GetEngine().GamePack.SpellControl.FindSpell(SpellId.FromInt32(spellId));
                if (spell is not null && spell.SpellControlTypes.Contains(SpellControlTypes.Combat) && source.GetCastingPointsMax() >= spell.GetCastingManaWithOriginalSlip())
                {
                    spell.FastBattleGetDamageValues(attacker, target: defender, wallSituation, values: ref spellDamageValues);
                    if (damageValues.SourceDamage < spellDamageValues.SourceDamage)
                    {
                        damageValues = spellDamageValues;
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
            sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(attacker.GetPlayer());
            PlayerMagicControl magic = GetEngine().StrategicMap.Players.GetPlayers(playerNumber).MagicControl;
            Troop source = attackerUnit.Troop;
            AbilityDamageValues spellDamageValues = default;
            for (int i = magic.Spells.Count - 1; i >= 0; i--)
            {
                int spellId = magic.Spells[i];
                Spell? spell = GetEngine().GamePack.SpellControl.FindSpell(SpellId.FromInt32(spellId));
                if (spell is not null && spell.SpellControlTypes.Contains(SpellControlTypes.Combat) && source.GetCastingPoints() >= spell.GetCastingManaWithOriginalSlip())
                {
                    spell.FastBattleGetDamageValues(attacker, target: defender, wallSituation: WallSituation.None, values: ref spellDamageValues);
                    if (damageValues.SourceDamage < spellDamageValues.SourceDamage)
                    {
                        damageValues = spellDamageValues;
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
            int spellIndex = magic.Spells.Count;
            SpellCombatInfo info = default;
            string error = "";
            while (!result && spellIndex != 0)
            {
                spellIndex -= 1;
                int spellId = magic.Spells[spellIndex];
                Spell? spell = GetEngine().GamePack.SpellControl.FindSpell(SpellId.FromInt32(spellId));
                if (spell is not null && spell.SpellType == SpellType.Combat)
                {
                    spell.GetCombatInfo(troop, ref info);
                    bool canBreachWall = info.DamageTypes.Contains(DamageTypes.Wall);
                    if (canBreachWall)
                    {
                        canBreachWall = hero.CanCastCombatSpell(SpellId.FromInt32(magic.Spells[spellIndex]), reason: ref error);
                    }

                    result = canBreachWall;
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
