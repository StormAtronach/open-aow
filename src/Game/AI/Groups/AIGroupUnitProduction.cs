#nullable disable warnings
// Translated from AoWE.pas.
using Aow.Engine.Nodes;

using Aow.Game.Units;

namespace Aow.Game.AI.Groups;

// references, unit, production location, gold, mana, upkeep, production time, priority,
// research
public sealed class AIGroupUnitProduction(CustomNode? owner) : EngineObject(owner), IOwned<AIGroupUnitProductionList>, IOwnedSink<AIGroupUnitProductionList>, IRefCounted
{
    // A reference list holds the production and owns it only while the list saves or loads it, and
    // nothing else owns it. AcceptsOwner admits only that list.
    public new AIGroupUnitProductionList Owner => GetOwner<AIGroupUnitProductionList>();

    protected sealed override bool AcceptsOwner(CustomNode owner) => owner is AIGroupUnitProductionList;

    void IOwnedSink<AIGroupUnitProductionList>.SetOwner(AIGroupUnitProductionList owner) => SetOwner(owner);

    private int _refCount = 1;

    public Unit? Unit { get; private set; }
    public AIGroupProductionLocation? ProductionLocation { get; private set; }
    public int Gold { get; set; }
    public int Mana { get; set; }
    public int GoldUpkeep { get; set; }
    public int ManaUpkeep { get; set; }
    public int ProductionTime { get; set; }
    public int Priority { get; set; }
    public bool Research { get; set; }

    // AIGroup.pas:2395
    public override void Dispose()
    {
        SetU(null);
        SetProductionLocation(null);
        base.Dispose();
    }

    // AIGroup.pas:2402
    public override int AddRef()
    {
        _refCount += 1;
        return _refCount;
    }

    // AIGroup.pas:2408
    public override int Release()
    {
        _refCount -= 1;
        int count = _refCount;
        int result = count;
        if (count == 0)
        {
            Dispose();
        }

        return result;
    }

    // AIGroup.pas:2415
    public void SetU(Unit? unit)
    {
        if (unit != Unit)
        {
            Unit previous = Unit;
            if (unit is not null)
            {
                if (unit.IsProductionPrototype)
                {
                    unit.ProductionAttached();
                }
                else
                {
                    _ = unit.AddRef();
                }
            }

            Unit = unit;
            if (previous is not null)
            {
                if (previous.IsProductionPrototype)
                {
                    previous.ProductionDetached();
                }
                else
                {
                    _ = previous.Release();
                }
            }
        }
    }

    // AIGroup.pas:2425
    public void SetProductionLocation(AIGroupProductionLocation? location)
    {
        if (location != ProductionLocation)
        {
            _ = (ProductionLocation?.Release());

            _ = (location?.AddRef());
            ProductionLocation = location;
        }
    }
}
