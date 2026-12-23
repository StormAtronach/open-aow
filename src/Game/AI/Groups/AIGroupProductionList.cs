// Translated from AoWE.pas.
using Aow.Engine.Nodes;

using Aow.Game.Combat;

using Aow.Game.Magic.Abilities;

using Aow.Game.World.Structures;
using Aow.Rtl;

namespace Aow.Game.AI.Groups;

// { Interface declaration run owned by P5. }
// children
public sealed class AIGroupProductionList(CustomNode owner) : OwningNode(owner), IChildList<AIGroupProduction>
{
    // The child in slot index, read as the original reads the list, without a range check.
    // AcceptsChild admits only an AIGroupProduction.
    public AIGroupProduction this[int index] => GetChild<AIGroupProduction>(index);

    protected sealed override bool AcceptsChild(EngineObject child) => child is AIGroupProduction;

    int IChildSink<AIGroupProduction>.AddChild(AIGroupProduction child) => AddChild(child);

    // AIGroup.pas:1
    public AIGroupProduction GetProductions(int index) => this[index];

    // AIGroup.pas:6. GetProductions(i) is the child, and the sum reads each troop's strength.
    public int GetStrengthMax(DamageTypes damageTypes) => this.Sum(production => production.Troop.GetStrengthMax(damageTypes));

    // AIGroup.pas:15
    public void Add(ProductionControl control, Troop troop)
    {
        _ = new AIGroupProduction(this)
        {
            Control = control,
            Troop = troop
        };
    }

    // AIGroup.pas:24
    public void Delete(int index) => GetProductions(index)?.Dispose();

    // AIGroup.pas:29
    public void DeleteUnit(Troop troop)
    {
        int index = IndexOfU(troop);
        if (index != -1)
        {
            GetProductions(index)?.Dispose();
        }
    }

    // AIGroup.pas:37
    public void ChangeGroup(int index, AIGroup group)
    {
        AIGroupProduction aiGroupProduction = GetProductions(index);
        aiGroupProduction.Control.Settings.GroupId = group.GroupId;
        aiGroupProduction.SetOwner(group.Productions);
    }

    // AIGroup.pas:46
    public int IndexOfU(Troop troop) => this.FindLastIndex(production => troop == production.Troop);
}
