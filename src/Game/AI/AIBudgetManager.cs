// Translated from AoWE.pas.
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Host;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.AI;

// player, budgets, income/reserve factors, production upkeep, available upkeep, pool, savings
// budget
public sealed class AIBudgetManager : EngineObject, IEngineAttachment
{
    // AI.pas:1712
    public AIBudgetManager(CustomNode? owner) : base(owner)
    {
        Budgets = new AIBudgetList(null) { Holder = CreationHolder() };
        _goldIncomeFactor = (float)0.75;
        _manaIncomeFactor = (float)0.75;
        _goldReserveFactor = (float)0.5;
        _manaReserveFactor = (float)0.5;
    }

    // The player sets itself in the initializer.
    public Player Player { get; init; } = null!;
    public AIBudgetList Budgets { get; }

    private readonly float _goldIncomeFactor;
    private readonly float _manaIncomeFactor;
    private readonly float _goldReserveFactor;
    private readonly float _manaReserveFactor;

    public int ProductionGoldUpkeep { get; set; }
    public int ProductionManaUpkeep { get; set; }
    public int GoldUpkeep { get; set; }
    public int ManaUpkeep { get; set; }
    public int Gold { get; set; }
    public int Mana { get; set; }

    // The notice that attaches the engine finds or makes it for every player that is not human. A human player has
    // none, and a reader that asks for that state reads the nullable twin.
    [AllowNull]
    public AIBudget DefaultBudget { get => field!; private set; }
    public AIBudget? DefaultBudgetOrNull => DefaultBudget;

    // AI.pas:1722
    public override void Dispose()
    {
        Budgets.Dispose();
        base.Dispose();
    }

    // AI.pas:1728
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        persister.Object("Budgets", objectValue: Budgets);
        Gold = persister.Int32("Gold", value: Gold);
        Mana = persister.Int32("Mana", value: Mana);
        GoldUpkeep = persister.Int32("GoldUpkeep", value: GoldUpkeep);
        ManaUpkeep = persister.Int32("ManaUpkeep", value: ManaUpkeep);
        ProductionGoldUpkeep = persister.Int32("ProductionGoldUpkeep", value: ProductionGoldUpkeep);
        ProductionManaUpkeep = persister.Int32("ProductionManaUpkeep", value: ProductionManaUpkeep);
    }

    // AI.pas:2166. A played save that omitted the savings budget keeps that omission. A new map
    // and an attach outside a load still construct one. The emulation switch constructs one.
    public void AttachToEngineAfterChildren(GameEngine engine)
    {
        if (Player.PlayerType != PlayerType.Human)
        {
            DefaultBudget = Budgets.FindChild<AIBudget>(AISavingsBudget.ClassId);
            if (DefaultBudgetOrNull is null && ConstructsMissingSavingsBudget(engine))
            {
                DefaultBudget = new AISavingsBudget(null) { Holder = CreationHolder() };
                DefaultBudget.SetOwner(Budgets);
            }
        }
    }

    private bool ConstructsMissingSavingsBudget(GameEngine engine)
        => GateSwitches.EmulateOriginalBugs
            || (engine.Status & HexSpriteEngineStatuses.LoadingHsm) == HexSpriteEngineStatuses.None
            || engine.StrategicMap.Day == 0;

    // AI.pas:1740. GoldUpkeep is a field. Sum reads every budget, so the direction does not change the total.
    public int GetBudgetGoldUpkeep() => Budgets.Sum(static budget => budget.GoldUpkeep);

    // AI.pas:1749
    public int GetBudgetManaUpkeep() => Budgets.Sum(static budget => budget.ManaUpkeep);

    // AI.pas:1758
    public int GetReservedBudgetGold() => Budgets.Sum(static budget => budget.Gold);

    // AI.pas:1767
    public int GetReservedBudgetMana() => Budgets.Sum(static budget => budget.Mana);

    // AI.pas:1776
    public int GetRequiredBudgetDayGold() => Budgets.Sum(static budget => budget.DayGold);

    // AI.pas:1785
    public int GetRequiredBudgetDayMana() => Budgets.Sum(static budget => budget.DayMana);

    // AI.pas:1794
    public void UpdateBudgetDayRequirements()
    {
        for (int i = Budgets.Count - 1; i >= 0; i--)
        {
            Budgets.GetBudgets(i).UpdateDayRequirements();
        }
    }

    // AI.pas:1802
    public void UpdateProductionUpkeep()
    {
        ProductionManaUpkeep = 0;
        ProductionGoldUpkeep = 0;
        List<string>? productionStates = HeadlessHooks.LoadProbe is null ? null : [];
        for (int i = Player.ProductionControls.Count - 1; i >= 0; i--)
        {
            ProductionControl control = Player.ProductionControls[i];
            if (control.Status == ProductionControlStatus.Producing && control.Queue.GetItem(0).Order is ProduceUnit && control.Settings.Unit is not null)
            {
                ProductionGoldUpkeep += control.Settings.GoldUpkeep;
                ProductionManaUpkeep += control.Settings.ManaUpkeep;
            }

            productionStates?.Add($"{control.Location.X},{control.Location.Y},{control.Location.MapLevel}:{(int)control.Status}:{control.Queue.Count}:{control.Settings.Unit?.UnitId ?? 0}:{control.Settings.GoldUpkeep}");
        }

        if (HeadlessHooks.LoadProbe is { } productionProbe)
        {
            int seat = PlayerIdExtensions.ToOriginal(Player.PlayerIndex);
            productionProbe($"production-upkeep day={GetEngine().StrategicMap.Day} seat={seat} gold={ProductionGoldUpkeep} controls={string.Join(",", values: productionStates!)}");
        }
    }

    // AI.pas:1825. GetGroups(i) is the child the list enumerates. GetGoldBudget returns a field.
    public int GetGroupsGoldBudget() => Player.AIGroups.Sum(static group => group.GetGoldBudget());

    // AI.pas:1837
    public int GetGroupsManaBudget() => Player.AIGroups.Sum(static group => group.GetManaBudget());

    // AI.pas:1849
    public void ReserveForBudgets(int gold, int mana)
    {
        int goldLeft = gold;
        int manaLeft = mana;
        int totalGold = GetRequiredBudgetDayGold();
        int totalMana = GetRequiredBudgetDayMana();
        int index = Budgets.Count;
        while (index != 0 && (goldLeft > 0 || manaLeft > 0))
        {
            index -= 1;
            int budgetGold;
            if (totalGold != 0)
            {
                budgetGold = Round((double)(Budgets.GetBudgets(index).DayGold * gold) / totalGold);
                if (budgetGold > Budgets.GetBudgets(index).DayGold)
                {
                    budgetGold = Budgets.GetBudgets(index).DayGold;
                }

                if (budgetGold > goldLeft)
                {
                    budgetGold = goldLeft;
                }
            }
            else
            {
                budgetGold = 0;
            }

            int budgetMana;
            if (totalMana != 0)
            {
                budgetMana = Round((double)(Budgets.GetBudgets(index).DayMana * mana) / totalMana);
                if (budgetMana > Budgets.GetBudgets(index).DayMana)
                {
                    budgetMana = Budgets.GetBudgets(index).DayMana;
                }

                if (budgetMana > manaLeft)
                {
                    budgetMana = manaLeft;
                }
            }
            else
            {
                budgetMana = 0;
            }

            AIBudget aiBudget = Budgets.GetBudgets(index);
            aiBudget.Gold += budgetGold;
            aiBudget.Mana += budgetMana;
            aiBudget.DayGold -= budgetGold;
            aiBudget.DayMana -= budgetMana;

            goldLeft -= budgetGold;
            manaLeft -= budgetMana;
        }
    }

    // AI.pas:1887
    public void ReturnFromBudgets(int gold, int mana)
    {
        int goldLeft = gold;
        int manaLeft = mana;
        int totalGold = GetReservedBudgetGold();
        int totalMana = GetReservedBudgetMana();
        int index = Budgets.Count;
        while (index != 0 && (goldLeft > 0 || manaLeft > 0))
        {
            index -= 1;
            int budgetGold;
            if (totalGold != 0 && goldLeft > 0)
            {
                budgetGold = Round((double)(Budgets.GetBudgets(index).Gold * gold) / totalGold) + 1;
                if (budgetGold > Budgets.GetBudgets(index).Gold)
                {
                    budgetGold = Budgets.GetBudgets(index).Gold;
                }

                if (budgetGold > goldLeft)
                {
                    budgetGold = goldLeft;
                }
            }
            else
            {
                budgetGold = 0;
            }

            int budgetMana;
            if (totalMana != 0 && manaLeft > 0)
            {
                int reserved = GateSwitches.EmulateOriginalBugs ? Budgets.GetBudgets(index).Gold : Budgets.GetBudgets(index).Mana;
                budgetMana = Round((double)(reserved * mana) / totalMana) + 1;
                if (budgetMana > Budgets.GetBudgets(index).Mana)
                {
                    budgetMana = Budgets.GetBudgets(index).Mana;
                }

                if (budgetMana > manaLeft)
                {
                    budgetMana = manaLeft;
                }
            }
            else
            {
                budgetMana = 0;
            }

            AIBudget aiBudget = Budgets.GetBudgets(index);
            aiBudget.Gold -= budgetGold;
            aiBudget.Mana -= budgetMana;

            goldLeft -= budgetGold;
            manaLeft -= budgetMana;
        }
    }

    // AI.pas:1924
    public void ValidateReservations()
    {
        int gold = GetReservedBudgetGold() - Player.Gems;
        int mana = GetReservedBudgetMana() - Player.MagicControl.Mana;
        if (gold < 0)
        {
            gold = 0;
        }

        if (mana < 0)
        {
            mana = 0;
        }

        if (gold > 0 || mana > 0)
        {
            GetEngine().OutputDebugMessage(DebugChannel.Temporary, S: $"RETURNING FROM BUDGETS (GOLD:{gold.ToString(CultureInfo.InvariantCulture)}/MANA:{mana.ToString(CultureInfo.InvariantCulture)})");
            ReturnFromBudgets(gold, mana);
        }
    }

    // AI.pas:1940
    public void OutputDebugInfo()
    {
        for (int i = 0, last = Budgets.Count - 1; i <= last; i++)
        {
            Budgets.GetBudgets(i).OutputDebugInfo();
        }

        int groupsGoldBudget = GetGroupsGoldBudget();
        int groupsManaBudget = GetGroupsManaBudget();
        GetEngine().OutputDebugMessage(DebugChannel.Temporary, S: $"GROUPS BUDGET (GOLD:{groupsGoldBudget.ToString(CultureInfo.InvariantCulture)}/MANA:{groupsManaBudget.ToString(CultureInfo.InvariantCulture)})");
        GetEngine().OutputDebugMessage(DebugChannel.Temporary, S: $"POOL (GOLD:{Gold.ToString(CultureInfo.InvariantCulture)}/MANA:{Mana.ToString(CultureInfo.InvariantCulture)})");
        GetEngine().OutputDebugMessage(DebugChannel.Temporary, S: $"REAL (GOLD:{Player.Gems.ToString(CultureInfo.InvariantCulture)}/MANA:{Player.MagicControl.Mana.ToString(CultureInfo.InvariantCulture)})");
    }

    // AI.pas:1954
    public void ValidateManaUpkeep()
    {
        if (ManaUpkeep < 0)
        {
            _ = Player.MagicControl.AIOverrideUpkeep(16777215, amount: unchecked(-ManaUpkeep));
        }
    }

    // AI.pas:1960
    public void UpdateBudgets()
    {
        ValidateReservations();
        UpdateProductionUpkeep();
        UpdateBudgetDayRequirements();
        int reservedBudgetGold = GetReservedBudgetGold();
        int groupsGoldBudget = GetGroupsGoldBudget();
        int gold = Player.Gems - reservedBudgetGold - groupsGoldBudget;
        int reservedBudgetMana = GetReservedBudgetMana();
        int groupsManaBudget = GetGroupsManaBudget();
        int mana = Player.MagicControl.Mana - reservedBudgetMana - groupsManaBudget;
        int upkeep = Player.GetUpkeep();
        int budgetGoldUpkeep = GetBudgetGoldUpkeep();
        int goldUpkeep = upkeep + ProductionGoldUpkeep + budgetGoldUpkeep;
        int manaUpkeep = Player.MagicControl.GetManaUpkeep();
        int budgetManaUpkeep = GetBudgetManaUpkeep();
        int totalManaUpkeep = manaUpkeep + ProductionManaUpkeep + budgetManaUpkeep;
        GoldUpkeep = Round((double)Player.Income * _goldIncomeFactor) - goldUpkeep;
        if (HeadlessHooks.LoadProbe is { } budgetProbe)
        {
            int seat = PlayerIdExtensions.ToOriginal(Player.PlayerIndex);
            budgetProbe($"budget day={GetEngine().StrategicMap.Day} seat={seat} type={Player.PlayerType} income={Player.Income} upkeep={upkeep} production={ProductionGoldUpkeep} budget={budgetGoldUpkeep} goldUpkeep={GoldUpkeep}");
        }

        ManaUpkeep = Round((double)Player.MagicControl.GetManaIncome() * _manaIncomeFactor) - totalManaUpkeep;
        if (ManaUpkeep < 0)
        {
            ValidateManaUpkeep();
        }

        int requiredGold = GetRequiredBudgetDayGold();
        int requiredMana = GetRequiredBudgetDayMana();
        int reserveGold = Round((double)gold * _goldReserveFactor);
        int reserveMana = Round((double)mana * _manaReserveFactor);
        if (reserveGold > requiredGold)
        {
            reserveGold = requiredGold;
        }

        if (reserveMana > requiredMana)
        {
            reserveMana = requiredMana;
        }

        ReserveForBudgets(reserveGold, mana: reserveMana);
        Gold = gold - reserveGold;
        Mana = mana - reserveMana;
    }

    // AI.pas:1985
    public bool RequestProductionExpense(int gold, int goldUpkeep, int mana, int manaUpkeep) => (gold == 0 || gold <= Gold) && (mana == 0 || mana <= Mana) && (goldUpkeep == 0 || goldUpkeep <= GoldUpkeep) && (manaUpkeep == 0 || manaUpkeep <= ManaUpkeep);

    // AI.pas:1993
    public bool RequestProductionExpense(int gold, int goldUpkeep, int mana, int manaUpkeep, AIBudget budget)
    {
        int availableGold = Gold;
        int availableMana = Mana;
        if (budget is not null)
        {
            availableGold += budget.Gold;
            availableMana += budget.Mana;
        }

        return (gold == 0 || availableGold >= gold) && (mana == 0 || mana <= availableMana) && (goldUpkeep == 0 || GoldUpkeep >= goldUpkeep) && (manaUpkeep == 0 || ManaUpkeep >= manaUpkeep);
    }

    // AI.pas:2010
    public bool ProductionExpenseMade(int gold, int goldUpkeep, int mana, int manaUpkeep)
    {
        if (RequestProductionExpense(gold, goldUpkeep, mana, manaUpkeep))
        {
            if (gold < 0)
            {
                gold = 0;
            }

            if (mana < 0)
            {
                mana = 0;
            }

            if (manaUpkeep < 0)
            {
                manaUpkeep = 0;
            }

            if (goldUpkeep < 0)
            {
                goldUpkeep = 0;
            }

            Gold -= gold;
            Mana -= mana;
            GoldUpkeep -= goldUpkeep;
            ManaUpkeep -= manaUpkeep;
            ProductionGoldUpkeep += goldUpkeep;
            ProductionManaUpkeep += manaUpkeep;
            return true;
        }
        else
        {
            return false;
        }
    }

    // AI.pas:2029
    public bool RequestBudgetExpense(int gold, int mana, AIBudget budget, bool usePool)
    {
        int availableGold = 0;
        int availableMana = 0;
        if (budget is not null)
        {
            availableGold += budget.Gold;
            availableMana += budget.Mana;
        }

        if (usePool)
        {
            availableGold += Gold;
            availableMana += Mana;
        }

        return (gold == 0 || gold <= availableGold) && (mana == 0 || mana <= availableMana);
    }

    // AI.pas:2049
    public bool BudgetExpenseMade(int gold, int mana, AIBudget budget, ExpenseMode mode)
    {
        if (RequestBudgetExpense(gold, mana, budget, usePool: mode != ExpenseMode.Budget))
        {
            if (gold < 0)
            {
                gold = 0;
            }

            if (mana < 0)
            {
                mana = 0;
            }

            if (mode == ExpenseMode.PoolThenBudget)
            {
                if (gold < Gold)
                {
                    Gold -= gold;
                    gold = 0;
                }
                else
                {
                    gold -= Gold;
                    Gold = 0;
                }

                if (mana < Mana)
                {
                    Mana -= mana;
                    mana = 0;
                }
                else
                {
                    mana -= Mana;
                    Mana = 0;
                }
            }

            if (budget is not null)
            {
                if (gold < budget.Gold)
                {
                    budget.Gold -= gold;
                    gold = 0;
                }
                else
                {
                    gold -= budget.Gold;
                    budget.Gold = 0;
                }

                if (mana < budget.Mana)
                {
                    budget.Mana -= mana;
                    mana = 0;
                }
                else
                {
                    mana -= budget.Mana;
                    budget.Mana = 0;
                }
            }

            if (mode == ExpenseMode.BudgetThenPool)
            {
                if (gold < Gold)
                {
                    Gold -= gold;
                }
                else
                {
                    Gold = 0;
                }

                if (mana < Mana)
                {
                    Mana -= mana;
                }
                else
                {
                    Mana = 0;
                }
            }

            return true;
        }
        else
        {
            return false;
        }
    }

    // AI.pas:2113
    public bool RequestBudgetExpense(int gold, int mana, int goldUpkeep, int manaUpkeep, AIBudget budget, bool usePool)
    {
        if (gold < 0)
        {
            gold = 0;
        }

        if (mana < 0)
        {
            mana = 0;
        }

        if (manaUpkeep < 0)
        {
            manaUpkeep = 0;
        }

        if (goldUpkeep < 0)
        {
            goldUpkeep = 0;
        }

        return RequestBudgetExpense(gold, mana, budget, usePool) && (goldUpkeep == 0 || goldUpkeep <= GoldUpkeep) && (manaUpkeep == 0 || manaUpkeep <= ManaUpkeep);
    }

    // AI.pas:2124
    public bool BudgetExpenseMade(int gold, int mana, int goldUpkeep, int manaUpkeep, AIBudget budget, ExpenseMode mode)
    {
        bool result;
        if (RequestBudgetExpense(gold, mana, goldUpkeep, manaUpkeep, budget, usePool: mode != ExpenseMode.Budget))
        {
            if (gold < 0)
            {
                gold = 0;
            }

            if (mana < 0)
            {
                mana = 0;
            }

            if (manaUpkeep < 0)
            {
                manaUpkeep = 0;
            }

            if (goldUpkeep < 0)
            {
                goldUpkeep = 0;
            }

            result = BudgetExpenseMade(gold, mana, budget, mode);
            GoldUpkeep -= goldUpkeep;
            ManaUpkeep -= manaUpkeep;
        }
        else
        {
            return false;
        }

        return result;
    }

    // AI.pas:2139
    public bool RequestExpense(int gold, int mana) => gold >= 0 && mana >= 0 && gold <= Gold && mana <= Mana;

    // AI.pas:2144
    public bool ExpenseMade(int gold, int mana)
    {
        if (RequestExpense(gold, mana))
        {
            if (gold < 0)
            {
                gold = 0;
            }

            if (mana < 0)
            {
                mana = 0;
            }

            Gold -= gold;
            Mana -= mana;
            return true;
        }
        else
        {
            return false;
        }
    }

    // AI.pas:2157
    public bool ReturnExpense(int gold, int mana)
    {
        if (gold < 0)
        {
            gold = 0;
        }

        if (mana < 0)
        {
            mana = 0;
        }

        Gold += gold;
        Mana += mana;
        return true;
    }

    public enum ExpenseMode : byte
    {
        Budget = 0, BudgetThenPool = 1, PoolThenBudget = 2
    }
}
