#nullable disable warnings
// Translated from AoWE.pas.
using System.Globalization;
using Aow.Engine.Nodes;

using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Rtl;
using Aow.Rtl.Host;

namespace Aow.Game.Combat;

// wall siege object count
public sealed class FastBattle(CustomNode owner) : Battle(owner)
{
    // AIGroup.pas:7128
    public new const int ClassId = 131_760;

    public int WallSiegeObjectCount { get; set; }

    // AIGroup.pas:7175
    public override CombatUnit CreateCombatUnit() => new FastBattleUnit(null) { Holder = CreationHolder() };

    // AIGroup.pas:7203
    public override bool Setup(byte attackerPlayerNumber, int attackerRelation, int attackerX, int attackerY, int attackerL, byte defenderPlayer, int defenderRelation, int x, int y, int L, bool logActions) => base.Setup(attackerPlayerNumber, attackerRelation, attackerX, attackerY, attackerL, defenderPlayer, defenderRelation, x, y, L, logActions);

    // AIGroup.pas:7310
    public override CombatResult Execute()
    {
        _ = base.Execute();
        CombatResult = CombatResult.Busy;
        string header;
        if (ValidateWallBreaching())
        {
            if (Sides[(int)CombatSideIndex.Defender].GetUndestroyedConquerObjects() != 0)
            {
                CombatSide side = Sides[(int)CombatSideIndex.Defender];
                if (side.Count > side.ConquerCount)
                {
                    while (!Terminated)
                    {
                        if (ValidateWallBreaching())
                        {
                            ExecuteCombatRound();
                        }
                        else
                        {
                            Terminate();
                        }

                        CheckTerminate();
                    }

                    UpdateStatus();
                    header = GetCombatResultText();
                    SetLogbookHeader(header);
                }
                else
                {
                    CombatResult = CombatResult.CannotInflictDamage;
                    header = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CannotInflictDamageText);
                    SetLogbookHeader(header);
                }
            }
            else
            {
                CombatResult = CombatResult.NoDefenders;
            }
        }
        else
        {
            header = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CannotBreachWallText);
            SetLogbookHeader(header);
            CombatResult = CombatResult.CannotBreachWall;
        }

        return CombatResult;
    }

    // AIGroup.pas:7160
    public override void Initialize() => base.Initialize();

    // AIGroup.pas:7165
    public override void Activate() => base.Activate();

    // AIGroup.pas:7170
    public override void Deactivate() => base.Deactivate();

    // AIGroup.pas:7144
    public int GetRoundDistanceMax()
    {
        int result = 0;
        int index = CombatData.GetCount();
        while (index != 0)
        {
            index -= 1;
            CombatObject combatObject = CombatData.GetObjects(index);
            if (combatObject.GetEnabled())
            {
                if (result < combatObject.FastBattleRoundDistance())
                {
                    result = combatObject.FastBattleRoundDistance();
                }
            }
        }

        return result;
    }

    // AIGroup.pas:7208
    public bool AttackerCanCrushWall()
    {
        CombatSide side = Sides[(int)CombatSideIndex.Attacker];
        return side.FindLastIndex(static combatObject => !combatObject.Status.Contains(CombatObjectStatuses.Destroyed) && combatObject.WallCombatFeatures().Contains(WallCombatFeatures.WallBreaching)) != -1;
    }

    // AIGroup.pas:7226
    public int GetAttackerBallisticCombatValue()
    {
        CombatSide side = Sides[(int)CombatSideIndex.Attacker];
        return side.Sum(static combatObject => !combatObject.Status.Contains(CombatObjectStatuses.Destroyed) && combatObject.SupportCombatMode(CombatModes.MediumRange | CombatModes.LongRange) ? combatObject.CombatValue : 0);
    }

    // AIGroup.pas:7241
    public int GetDefenderBallisticCombatValue()
    {
        CombatSide side = Sides[(int)CombatSideIndex.Defender];
        return side.Sum(static combatObject => !combatObject.Status.Contains(CombatObjectStatuses.Destroyed) && combatObject.SupportCombatMode(CombatModes.MediumRange | CombatModes.LongRange) ? combatObject.CombatValue : 0);
    }

    // AIGroup.pas:7256
    public bool ValidateWallBreaching()
    {
        CombatWall? wall = CombatData.Wall;
        // The original refuses as soon as no siege object is left (AIGroup.pas:7256-7265). Issue 415 item 4
        // (owner's ruling of 2026-12-02, docs/specs/deviations.md section 7): the battle also goes on while
        // an attacker can damage a defender behind the wall. The gate's emulation keeps the original's rule.
        if (wall is not null && !wall.Status.Contains(CombatObjectStatuses.Destroyed) && WallSiegeObjectCount == 0 && (GateSwitches.EmulateOriginalBugs || !AttackerReachesBehindWall()))
        {
            CombatResult = CombatResult.CannotBreachWall;
            return false;
        }
        else
        {
            return true;
        }
    }

    // Whether an enabled attacking unit has a combat ability, or a spell it can cast, that damages an
    // enabled defending unit across the wall situation between them: a ranged attack of medium or long
    // range, a flier, or a spell. A melee or touch attack does not reach over a wall (the wall situation
    // in StrikeAbility.FastBattleGetDamageValues, and TouchAbility.CanTouch).
    private bool AttackerReachesBehindWall()
    {
        AbilityTypeList abilities = GetEngine().GamePack.AbilityControl.AbilitiesByType[(int)AbilityType.Combat];
        AbilityDamageValues values = default;
        foreach (CombatObject source in Sides[(int)CombatSideIndex.Attacker])
        {
            // A locked unit takes no command in the round (ExecuteCombatRound).
            if (source is not CombatUnit sourceUnit || !source.GetEnabled() || source.GetLocked())
            {
                continue;
            }

            foreach (CombatObject target in Sides[(int)CombatSideIndex.Defender])
            {
                if (target is not CombatUnit || !target.GetEnabled())
                {
                    continue;
                }

                WallSituation situation = GetWallSituation(source, target);
                for (int i = abilities.Count - 1; i >= 0; i--)
                {
                    Ability ability = abilities.GetAbility(i);
                    if (source.GetAbilityEnabled(ability.AbilityId))
                    {
                        values = default;
                        ability.FastBattleGetDamageValues(source, defender: target, wallSituation: situation, damageValues: ref values);
                        if (values.SourceDamage > 0)
                        {
                            return true;
                        }
                    }
                }

                // Spell casting is an enhancement, outside the combat list. A spell counts when the fast
                // battle can cast it now, by the tests of its own spell commands
                // (SpellCastingAbility.FastBattlePrefetchCombatCommands, AoWAb.PAS:4588).
                if (source.GetAbilityEnabled(AbilityId.SpellCasting) && CanCastSpellBehindWall(sourceUnit, target, situation))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Whether the unit has a combat spell it can cast in this battle that damages the target across the
    // wall situation. The tests are the spell command's: a human caster with a strategic cast in progress
    // casts nothing, the spell cheat opens every combat spell, and otherwise the caster casts a known combat
    // spell now (CanCastSpellInstantly, the hero's casting points and the player's mana). The prefetch's
    // strength test changes from round to round and stays out.
    private bool CanCastSpellBehindWall(CombatUnit source, CombatObject target, WallSituation situation)
    {
        Troop troop = source.Troop;
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.Players.GetPlayers(troop.Player).PlayerType == PlayerType.Human && troop.GetCastingSpellId() is not null)
        {
            return false;
        }

        PlayerMagicControl magic = strategicMap.Players.GetPlayers(troop.Player).MagicControl;
        SpellControl spells = GetEngine().GamePack.SpellControl;
        AbilityDamageValues values = default;
        string reason = "";
        if (magic.GetCheatEnabled())
        {
            foreach (CatalogSlot<Spell?> spellRow in CatalogSequence.Forward(spells.RegisteredSpells))
            {
                Spell? spell = spellRow.Entry;
                if (spell is not null && spell.SpellControlTypes.Contains(SpellControlTypes.Combat))
                {
                    values = default;
                    spell.FastBattleGetDamageValues(source, target: target, wallSituation: situation, ref values);
                    if (values.SourceDamage > 0)
                    {
                        return true;
                    }
                }
            }
        }
        else
        {
            for (int i = 0; i < magic.Spells.Count; i++)
            {
                Spell? spell = spells[SpellId.FromInt32(magic.Spells[i])];
                if (spell is not null && spell.SpellControlTypes.Contains(SpellControlTypes.Combat)
                    && troop.CanCastSpellInstantly(spell.SpellId, mana: spell.BaseManaCost, ref reason))
                {
                    values = default;
                    spell.FastBattleGetDamageValues(source, target: target, wallSituation: situation, ref values);
                    if (values.SourceDamage > 0)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    // AIGroup.pas:7268
    public void ExecuteCombatRound()
    {
        NewRound();
        bool idle = true;
        CombatObjectList objects = [];
        int round = Round;
        SetLogbookHeader(AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_roundFormat), arguments: [round.ToString(CultureInfo.InvariantCulture)]));
        for (int playerIndex = 0, last = CombatData.TurnOrder.Count - 1; playerIndex <= last; playerIndex++)
        {
            NewTurn(CombatData.TurnOrder[playerIndex]);
            objects.Clear();
            int index = CombatData.GetCount() - 1;
            for (; index >= 0; index -= 1)
            {
                CombatObject combatObject = CombatData.GetObjects(index);
                if (combatObject.CombatPlayer == (sbyte)CombatData.CurrentPlayer && combatObject.GetEnabled() && !combatObject.GetLocked() && !combatObject.Status.Contains(CombatObjectStatuses.TurnDone))
                {
                    _ = objects.Add(combatObject);
                }
            }

            int moveCost = 0;
            do
            {
                index = objects.Count;
                while (index != 0)
                {
                    index -= 1;
                    if (objects.GetObject(index).GetEnabled())
                    {
                        if (objects.GetObject(index).FastBattleExecute(moveCost))
                        {
                            idle = false;
                            objects.Delete(index);
                        }
                    }
                }

                moveCost += 1;
            }
            while (!(moveCost >= 3));
        }

        if (idle)
        {
            if (Round > GetRoundDistanceMax())
            {
                Terminate();
            }
        }
    }

    private static readonly string s_roundFormat = "Round: %s";
}
