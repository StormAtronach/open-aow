// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Combat.Actions;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Rtl;
using Aow.Rtl.Host;

using static Aow.Rtl.DelphiRounding;
namespace Aow.Game.Combat;

// round distance, state
public class FastBattleUnit(CustomNode? owner) : CombatUnit(owner)
{
    // AIGroup.pas:6778
    public new const int ClassId = 131_791;

    public int RoundDistance { get; set; }

    // Combat is assigned when the battle initializes the unit, after construction. A fast battle
    // creates only this unit, so the battle is a fast battle. Null stays null. Another battle fails.
    private FastBattle FastCombat => (FastBattle)Combat;

    public FastBattleUnitStates State { get; set; }

    // AIGroup.pas:6797
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        State = persister.Set("State", value: State);
    }

    // AIGroup.pas:6862
    public override void GetTargetCombatValueDamageValue(CombatObject target, out int combatValue, out int damageValue)
    {
        if (!Status.Contains(CombatObjectStatuses.Destroyed))
        {
            Troop? troop = Troop;
            combatValue = 0;
            damageValue = 0;
            AbilityTypeList abilities = GetEngine().GamePack.AbilityControl.AbilitiesByType[(int)AbilityType.Combat];
            AbilityDamageValues values = default;
            int abilityValue;
            Ability? ability;
            for (int i = abilities.Count - 1; i >= 0; i--)
            {
                ability = abilities.GetAbility(i);
                if (troop.GetAbilityEnabled(ability.AbilityId))
                {
                    ability.FastBattleGetDamageValues(this, defender: target, wallSituation: WallSituation.None, damageValues: ref values);
                    if (values.SourceDamage > 0)
                    {
                        abilityValue = values.SourceDamage * values.SourceDamage / (values.TargetDamage + values.SourceDamage);
                        if (abilityValue <= 0)
                        {
                            abilityValue = 1;
                        }

                        if (abilityValue > combatValue)
                        {
                            combatValue = abilityValue;
                        }

                        if (values.SourceDamage > damageValue)
                        {
                            damageValue = values.SourceDamage;
                        }
                    }
                }
            }

            if (troop.GetAbilityEnabled(AbilityId.SpellCasting))
            {
                ability = GetEngine().GamePack.AbilityControl[AbilityId.SpellCasting];
                ability.TacticalBattleGetDamageValues(this, defender: target, damageValues: ref values);
                if (values.SourceDamage > 0)
                {
                    abilityValue = values.SourceDamage * values.SourceDamage / (values.TargetDamage + values.SourceDamage);
                    if (abilityValue <= 0)
                    {
                        abilityValue = 1;
                    }

                    if (abilityValue > combatValue)
                    {
                        combatValue = abilityValue;
                    }

                    if (values.SourceDamage > damageValue)
                    {
                        damageValue = values.SourceDamage;
                    }
                }
            }
        }
        else
        {
            combatValue = 0;
            damageValue = 0;
        }
    }

    // AIGroup.pas:6913
    public override int GetTargetWallCombatValue(CombatObject target)
    {
        // A possessed unit leaves an entry without a unit. The original fails on it (deviations.md section 234).
        if (TroopOrNull is null && !GateSwitches.EmulateOriginalBugs)
        {
            return 0;
        }

        AbilityDamageValues values = default;
        Troop? troop = Troop;
        int bestValue = 0;
        WallSituation wall = Combat.CombatData.Players.GetPlayers(CombatPlayer).SideIndex == 1 ? WallSituation.Source : WallSituation.Target;

        AbilityTypeList abilities = GetEngine().GamePack.AbilityControl.AbilitiesByType[(int)AbilityType.Combat];
        for (int i = abilities.Count - 1; i >= 0; i--)
        {
            Ability? ability = abilities.GetAbility(i);
            if (troop.GetAbilityEnabled(ability.AbilityId))
            {
                ability.FastBattleGetDamageValues(this, defender: target, wallSituation: wall, damageValues: ref values);
                if (values.SourceDamage > 0)
                {
                    int abilityValue = values.SourceDamage * values.SourceDamage / (values.TargetDamage + values.SourceDamage);
                    if (abilityValue <= 0)
                    {
                        abilityValue = 1;
                    }

                    if (abilityValue > bestValue)
                    {
                        bestValue = abilityValue;
                    }
                }
            }
        }

        return bestValue;
    }

    // AIGroup.pas:6946
    public override int GetTargetPriority()
    {
        if (TargetPriorityInvalid)
        {
            try
            {
                int index;
                int combatValue;
                CombatObject target;
                int count;
                if (Combat.CombatData.WallType == 0 || Combat.CombatData.WallBreached)
                {
                    TargetPriority = 0;
                    count = TargetedBy.Count(static attacker => attacker.CombatValue == 0);
                    index = Targets.Count - 1;
                    for (; index >= 0; index -= 1)
                    {
                        combatValue = Targets[index].CombatValue;
                        if (combatValue != 0)
                        {
                            target = Targets[index].Target;
                            combatValue = Round((double)(combatValue * combatValue) / target.IncomingCombatValue);
                            TargetPriority += combatValue;
                        }
                    }

                    TargetPriority *= count + 2;
                    if (GateSwitches.EmulateOriginalBugs)
                    {
                        // deviations.md section 92. The original stores normalized priority in the strength cache.
                        index = TargetedBy.Count;
                        TargetStrength = index != 0 ? TargetPriority / index : 0;
                    }
                }
                else
                {
                    TargetPriority = 0;
                    count = TargetedBy.Count(static attacker => attacker.WallCombatValue == 0);
                    index = Targets.Count - 1;
                    for (; index >= 0; index -= 1)
                    {
                        combatValue = Targets[index].WallCombatValue;
                        if (combatValue != 0)
                        {
                            target = Targets[index].Target;
                            combatValue = Round((double)(combatValue * combatValue) / target.IncomingCombatValue);
                            TargetPriority += combatValue;
                        }
                    }

                    TargetPriority *= count + 2;
                    if (GateSwitches.EmulateOriginalBugs)
                    {
                        // deviations.md section 92. The original stores normalized priority in the strength cache.
                        index = TargetedBy.Count;
                        TargetStrength = index != 0 ? TargetPriority / index : 0;
                    }
                }

                TargetPriorityInvalid = false;
                int commandingTargetPriority = CommandingTargetPriority();
                TargetPriority += commandingTargetPriority * 2;
            }
            catch (Exception error)
            {
                HostLog.DebugFallback(RtlHost.Logger, error: error, location: "FastBattleUnit.GetTargetPriority");
            }
        }

        return TargetPriority;
    }

    // AIGroup.pas:6850
    public override void SetCombatPlayer(byte combatPlayerIndex)
    {
        base.SetCombatPlayer(combatPlayerIndex);
        UpdateWallSiegeObjectRegistration();
    }

    // AIGroup.pas:7011
    public override void Activate(Battle combat)
    {
        base.Activate(combat);
        if (combat is FastBattle)
        {
            UpdateWallSiegeObjectRegistration();
        }
    }

    // AIGroup.pas:7017
    public override void Deactivate()
    {
        base.Deactivate();
        if (Combat is FastBattle)
        {
            UpdateWallSiegeObjectRegistration();
        }
    }

    // AIGroup.pas:7002
    public override void Initialize(Battle combat)
    {
        base.Initialize(combat);
        Troop? troop = Troop;
        RoundDistance = troop is Leader or Hero ? 8 : 4;
    }

    // AIGroup.pas:6856
    public override int FastBattleRoundDistance()
    {
        int result = RoundDistance;
        if (State.Contains(FastBattleUnitStates.Vulnerable))
        {
            result -= 1;
        }

        return result;
    }

    // AIGroup.pas:7048
    public override bool FastBattleExecute(int moveCost)
    {
        FastBattle combat = FastCombat;
        CombatSideIndex side = Side;
        FastBattleCommandList fastBattleCommandList = new(this, combat, side: combat.Sides[(int)side]);
        Troop? troop = Troop;
        for (int abilityIndex = troop.GetAbilityCount() - 1; abilityIndex >= 0; abilityIndex--)
        {
            if (troop.GetAbilityEnabled(AbilityId.FromInt32(abilityIndex)))
            {
                Ability? ability = GetEngine().GamePack.AbilityControl[AbilityId.FromInt32(abilityIndex)];
                ability.FastBattlePrefetchCombatCommands(fastBattleCommandList);
            }
        }

        if (fastBattleCommandList.GetCount() == 0)
        {
            if (FastBattleBehindWall())
            {
                if (FastCombat.AttackerCanCrushWall() || FastCombat.GetAttackerBallisticCombatValue() > FastCombat.GetDefenderBallisticCombatValue() * 1.5)
                {
                    State |= FastBattleUnitStates.OutsideWall;
                    try
                    {
                        troop = Troop;
                        for (int abilityIndex = troop.GetAbilityCount() - 1; abilityIndex >= 0; abilityIndex--)
                        {
                            if (troop.GetAbilityEnabled(AbilityId.FromInt32(abilityIndex)))
                            {
                                Ability? ability = GetEngine().GamePack.AbilityControl[AbilityId.FromInt32(abilityIndex)];
                                ability.FastBattlePrefetchCombatCommands(fastBattleCommandList);
                            }
                        }
                    }
                    finally
                    {
                        State &= ~FastBattleUnitStates.OutsideWall;
                    }
                }
            }
        }

        if (Side == CombatSideIndex.Defender && AttackerCount == 0 && !Combat.CombatData.GetSideLeaderInvolved(1))
        {
            for (int i = fastBattleCommandList.GetCount() - 1; i >= 0; i--)
            {
                FastBattleCommand command = fastBattleCommandList[i];
                int hitPoints = HitPoints;
                if (command.TargetDamageValue >= hitPoints * 75)
                {
                    fastBattleCommandList.Delete(i);
                }
            }
        }

        bool executed;
        if (fastBattleCommandList.GetCount() != 0)
        {
            fastBattleCommandList.Sort();
            if (fastBattleCommandList[0].MoveCost <= moveCost)
            {
                FastBattleCommand command = fastBattleCommandList[0];
                FastBattleCommand bestCommand = fastBattleCommandList[0];
                combat.CommandStarted(command);
                executed = GetEngine().GamePack.AbilityControl[bestCommand.AbilityId].FastBattleExecuteCombatCommand(this, command: command);
                if (fastBattleCommandList[0].AbilityId == AbilityId.SpellCasting)
                {
                    UpdateWallSiegeObjectRegistration();
                }

                TurnDone();
            }
            else
            {
                executed = false;
            }
        }
        else
        {
            if (moveCost == 2)
            {
                if (CombatValue == 0 && IncomingCombatValue != 0 && Side == CombatSideIndex.Attacker && !GetLocked())
                {
                    FleeCombatAction action = new(null);
                    _ = RefCountedInitialization.Run(action, initialize: () =>
                    {
                        action.Holder = CreationHolder();
                        action.ObjectId = Id;
                    });
                    RefCountedInitialization.HandOffAndRelease(action, handOff: () => Combat.ExecuteCombatAction(action));
                    executed = true;
                }
                else
                {
                    executed = false;
                }
            }
            else
            {
                executed = false;
            }
        }

        fastBattleCommandList.Dispose();
        return executed;
    }

    // AIGroup.pas:7035
    public override bool FastBattleBehindWall()
    {
        // { Inner failure shares the validated-position return. }
        if (Side == CombatSideIndex.Defender && !State.Contains(FastBattleUnitStates.OutsideWall))
        {
            byte position = Position;
            // The position names the party of the unit. A party behind a wall has the wall in the battle.
            return (position & 0xF) <= 7 && position >>> 4 <= 7 && Combat.CombatData.Parties.GetParty((byte)(position >>> 4))!.Wall != 0 && !Combat.CombatData.Wall!.Status.Contains(CombatObjectStatuses.Destroyed);
        }

        return false;
    }

    // AIGroup.pas:7029
    public override bool FastBattleWallInBetween(int target) => !State.Contains(FastBattleUnitStates.OutsideWall) && Combat.GetWallInBetween(Position, target);

    // AIGroup.pas:6830
    public override void Show(int frame, int direction, int x, int y, in LockedSurface surface)
    {
        if (State.Contains(FastBattleUnitStates.OutsideWall))
        {
            ImageDraw.Required(GetEngine().GamePack.CombatImages, index: 21).Show(x + 10, y, lockedSurface: surface);
        }

        base.Show(frame, direction, x, y, surface);
    }

    // AIGroup.pas:6836
    public override int ShowAttackAnimation(int frame, int direction, int x, int y, in LockedSurface surface)
    {
        if (direction != 6 && State.Contains(FastBattleUnitStates.OutsideWall))
        {
            ImageDraw.Required(GetEngine().GamePack.CombatImages, index: 21).Show(x + 10, y, lockedSurface: surface);
        }

        return base.ShowAttackAnimation(frame, direction, x, y, surface);
    }

    // AIGroup.pas:6843
    public override int ShowHitAnimation(int frame, int direction, int x, int y, in LockedSurface surface)
    {
        if (State.Contains(FastBattleUnitStates.OutsideWall))
        {
            ImageDraw.Required(GetEngine().GamePack.CombatImages, index: 21).Show(x + 10, y, lockedSurface: surface);
        }

        // { The original uses the attack animation for this hit-animation override. }
        return base.ShowAttackAnimation(frame, direction, x, y, surface);
    }

    // AIGroup.pas:7023
    public override void DestroyObject()
    {
        base.DestroyObject();
        if (Combat is FastBattle)
        {
            UpdateWallSiegeObjectRegistration();
        }
    }

    // AIGroup.pas:6792
    public override void SetUnit(Troop? troop) => base.SetUnit(troop);

    // AIGroup.pas:6783
    public override void KillUnit()
    {
        Troop? troop = Troop;
        if (troop is Hero hero && Combat.Status.Contains(CombatStatuses.Executing))
        {
            CombatData combatData = Combat.CombatData;
            hero.DropItemsOnMap(GetEngine().StrategicMap, combatData.Location.X, combatData.Location.Y, L: combatData.Location.MapLevel);
        }

        base.KillUnit();
    }

    // AIGroup.pas:6803
    public bool CanCastWallSiegeSpell() => Troop.GetAbilityEnabled(AbilityId.SpellCasting) && GetEngine().GamePack.AbilityControl.GetAbility<SpellCastingAbility>(AbilityId.SpellCasting).CanCastBreachWallSpell(Troop);

    // AIGroup.pas:6809
    public void UpdateWallSiegeObjectRegistration()
    {
        bool registered = Status.Contains(CombatObjectStatuses.Activated) && Side == CombatSideIndex.Attacker && !Status.Contains(CombatObjectStatuses.Destroyed) && ((WallCombatFeaturesValue & (Game.Combat.WallCombatFeatures.WallBreaching | Game.Combat.WallCombatFeatures.WallPassing)) != Game.Combat.WallCombatFeatures.None || CanCastWallSiegeSpell());
        if (registered)
        {
            if (!State.Contains(FastBattleUnitStates.WallSiegeObjectRegistered))
            {
                FastCombat.WallSiegeObjectCount += 1;
                State |= FastBattleUnitStates.WallSiegeObjectRegistered;
            }
        }
        else
        {
            if (State.Contains(FastBattleUnitStates.WallSiegeObjectRegistered))
            {
                FastCombat.WallSiegeObjectCount -= 1;
                State &= ~FastBattleUnitStates.WallSiegeObjectRegistered;
            }
        }
    }
}
