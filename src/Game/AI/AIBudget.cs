// Translated from AoWE.pas.
using System.Globalization;
using Aow.Engine;
using Aow.Engine.Nodes;

using Aow.Formats.Tree;
using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.AI;

// priority, required gold/mana, upkeep, days, daily limits, daily requirements, gold/mana
public class AIBudget(CustomNode? owner) : EngineObject(owner)
{
    // AI.pas:1653
    public new const int ClassId = 131_740;

    public int Priority { get; set; }
    public int RequiredGold { get; set; }
    public int RequiredMana { get; set; }
    public int GoldUpkeep { get; set; }
    public int ManaUpkeep { get; set; }
    public int Days { get; set; }
    public int DayGoldMax { get; set; }
    public int DayManaMax { get; set; }
    public int DayGold { get; set; }
    public int DayMana { get; set; }
    public int Gold { get; set; }
    public int Mana { get; set; }

    // AI.pas:1658
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        Priority = persister.Int32("Priority", value: Priority);
        RequiredGold = persister.Int32("RequiredGold", value: RequiredGold);
        RequiredMana = persister.Int32("RequiredMana", value: RequiredMana);
        GoldUpkeep = persister.Int32("GoldUpkeep", value: GoldUpkeep);
        ManaUpkeep = persister.Int32("ManaUpkeep", value: ManaUpkeep);
        Gold = persister.Int32("Gold", value: Gold);
        Mana = persister.Int32("Mana", value: Mana);
        Days = persister.Int32("Days", value: Days);
        DayGoldMax = persister.Int32("DayGoldMax", value: DayGoldMax);
        DayManaMax = persister.Int32("DayManaMax", value: DayManaMax);
        DayGold = persister.Int32("DayGold", value: DayGold);
        DayMana = persister.Int32("DayMana", value: DayMana);
    }

    // AI.pas:1702
    public virtual bool Ready => RequiredGold == Gold && RequiredMana == Mana;

    // AI.pas:1678
    public virtual void OutputDebugInfo() => GetEngine().OutputDebugMessage(DebugChannel.Temporary, S: $"{GetType().Name} Gold:{Gold.ToString(CultureInfo.InvariantCulture)}/{RequiredGold.ToString(CultureInfo.InvariantCulture)} Mana:{Mana.ToString(CultureInfo.InvariantCulture)}/{RequiredMana.ToString(CultureInfo.InvariantCulture)}");

    // AI.pas:1675
    public virtual void Done()
    {
    }

    // AI.pas:1685
    public virtual void UpdateDayRequirements()
    {
        DayGold = RequiredGold - Gold;
        DayMana = RequiredMana - Mana;
        if (Days != 0)
        {
            if (Days > 1)
            {
                Days -= 1;
            }

            DayGold = Round((double)DayGold / Days);
            DayMana = Round((double)DayMana / Days);
        }
        else
        {
            if (DayGoldMax < DayGold)
            {
                DayGold = DayGoldMax;
            }

            if (DayManaMax < DayMana)
            {
                DayMana = DayManaMax;
            }
        }
    }
}
