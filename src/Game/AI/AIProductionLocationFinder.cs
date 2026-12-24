// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Game.AI.Groups;
using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;

namespace Aow.Game.AI;

// control, selector, mode, range, step, target range
public class AIProductionLocationFinder : AIGroupTask
{
    // AIGroup.pas:2303
    public AIProductionLocationFinder(CustomNode? owner) : base(owner)
    {
        AIMoveTargetSelector selector = new(null);
        try
        {
            selector.Holder = CreationHolder();
            Selector = selector;
        }
        catch
        {
            if (Selector is null)
            {
                selector.Dispose();
            }

            RefCountedInitialization.ReleaseOnFailure(this);
            throw;
        }
    }

    // Activate sets it before the task runs.
    private AIGroupControl _control = null!;

    public AIMoveTargetSelector Selector { get; }

    private Modes _mode;
    private int _range;
    private int _step;
    private int _targetRange;

    // AIGroup.pas:2309
    public override void Dispose()
    {
        // A task whose constructor threw is released half built, so this test is live.
        Selector?.Dispose();
        base.Dispose();
    }

    // AIGroup.pas:2315
    public override bool Busy => Selector.Status == AIMoveTargetSelectorStatus.Searching;

    // AIGroup.pas:2365
    public override bool Activate(AIGroupControl control)
    {
        _ = base.Activate(control);
        _control = control;
        if (_mode.Contains(Modes.CalculateMovePathBfs))
        {
            Selector.Mode |= AIMoveTargetSelectorModes.CreateMovePaths;
        }

        _ = Selector.Search(control);
        return true;
    }

    // AIGroup.pas:2375
    public override bool Process()
    {
        bool result;
        if (Selector.Status == AIMoveTargetSelectorStatus.Searching)
        {
            result = Selector.Process();
            if (!result)
            {
                Done();
            }
        }
        else
        {
            result = false;
            Done();
        }

        return result;
    }

    // AIGroup.pas:2352
    public virtual bool Setup(AIGroupControl control)
    {
        Reset();
        Selector.SourceLocation = control.Location;
        Selector.MovePointTable = control.MovePointTable;
        AITargetInfo targetInfo = Selector.TargetInfo;
        targetInfo.Player = control.Group.Player;
        Selector.TargetInfo = targetInfo;
        AITargetInfo targetInfo2 = Selector.TargetInfo;
        targetInfo2.IndependentRelation = (sbyte)control.Group.IndependentRelation;
        Selector.TargetInfo = targetInfo2;
        AITargetInfo targetInfo3 = Selector.TargetInfo;
        targetInfo3.Mode = AITargetMode.Produce;
        Selector.TargetInfo = targetInfo3;
        Selector.MovePointsMax = 75;
        _mode |= Modes.CalculateMovePathBfs;
        return true;
    }

    // AIGroup.pas:2320
    public void ProductionLocationFoundEvent(MoveTarget target, ref bool searchDone)
    {
        // The target of this search is a place with production.
        ProductionControl control = GetEngine().StrategicMap.MapContainer.GetField(target.Location.X, target.Location.Y, target.Location.MapLevel).GetProductionControl()!;
        if (_control.ProductionLocations.IndexOfPC(control) == -1)
        {
            AIGroupProductionLocation location = RefCountedInitialization.Run(
                () => new AIGroupProductionLocation(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.ProductionControl = control;
                    built.Location = target.Location;
                    built.MovePoints = target.MovePoints;
                    built.TransporterId = target.TransporterId;
                    if (_mode.Contains(Modes.CalculateMovePathBfs))
                    {
                        built.PathStrength = AbilityRules.GetMovePathBattleFieldStrength(_control.Group.Player, _control.Group.IndependentRelation, target.MovePath, _targetRange, _range, _step, engine: GetEngine());
                    }
                });
            bool isSearchDone = searchDone;
            RefCountedInitialization.HandOffAndRelease(location, handOff: () => _control.ProductionLocationFoundEvent(location, searchDone: isSearchDone));
        }
    }

    // AIGroup.pas:2342
    public void Reset()
    {
        Selector.Clear();
        Selector.SetTargetFoundHandler(ProductionLocationFoundEvent);
        _mode = Modes.None;
        _range = 8;
        _step = 1;
        _targetRange = 5;
    }

    [Flags]
    public enum Modes : byte
    {
        None = 0,
        CalculateMovePathBfs = 1 << 0,
    }
}
