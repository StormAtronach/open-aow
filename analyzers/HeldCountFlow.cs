using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Aow.Analyzers;

/// <summary>
/// The control flow half of AOW0006. It follows a raised count from its raise to its lower and tells whether a call
/// stands on the way that no <c>finally</c> block covers. The changes come from the operations of the source, which
/// the graph copies, so a change is found by its syntax.
/// </summary>
internal sealed class HeldCountFlow
{
    private readonly ControlFlowGraph _graph;
    private readonly ImmutableArray<ImmutableArray<Step>> _steps;

    private HeldCountFlow(ControlFlowGraph graph, IReadOnlyDictionary<SyntaxNode, CountChange> changes)
    {
        _graph = graph;
        _steps = [.. graph.Blocks.Select(block => Steps(block, changes: changes))];
    }

    /// <summary>The raises of the graph and of the functions in it that a call can leave raised, each with the lower it does not reach.</summary>
    public static IEnumerable<(CountChange Raise, CountChange Lower)> FindOpenRaises(ControlFlowGraph graph, IReadOnlyDictionary<SyntaxNode, CountChange> changes)
    {
        HeldCountFlow flow = new(graph, changes: changes);
        IEnumerable<ControlFlowGraph> functions = graph.LocalFunctions.Select(function => graph.GetLocalFunctionControlFlowGraph(function))
            .Concat(graph.Blocks.SelectMany(static block => Operations(block)).OfType<IFlowAnonymousFunctionOperation>().Select(function => graph.GetAnonymousFunctionControlFlowGraph(function)));
        return flow.FindOpenRaises().Concat(functions.SelectMany(function => FindOpenRaises(function, changes: changes)));
    }

    private IEnumerable<(CountChange Raise, CountChange Lower)> FindOpenRaises()
    {
        for (int i = 0; i < _steps.Length; i++)
        {
            for (int j = 0; j < _steps[i].Length; j++)
            {
                if (_steps[i][j].Change is { IsRaise: true } raise && FindOpenLower(raise, blockIndex: i, stepIndex: j + 1) is { } lower)
                {
                    yield return (raise, lower);
                }
            }
        }
    }

    // Follows every way from the raise. A way ends at the first lower of the count. IsOpen says that a call before it can throw past every lower.
    private CountChange? FindOpenLower(CountChange raise, int blockIndex, int stepIndex)
    {
        HashSet<(int Block, bool IsOpen)> seen = [];
        Stack<(int Block, int Step, bool IsOpen)> ways = new([(blockIndex, stepIndex, false)]);
        while (ways.TryPop(out (int Block, int Step, bool IsOpen) way))
        {
            BasicBlock block = _graph.Blocks[way.Block];
            bool isOpen = way.IsOpen;
            bool isCovered = IsCovered(block, raise: raise);
            CountChange? lower = null;
            foreach (Step step in _steps[way.Block].Skip(way.Step))
            {
                if (step.Change is { IsRaise: false } change && raise.IsLoweredBy(change))
                {
                    lower = change;
                    break;
                }

                if (step.IsCall && !isCovered)
                {
                    isOpen = true;
                    foreach (int handler in Handlers(block))
                    {
                        Follow(handler, isOpen: true);
                    }
                }
            }

            if (lower is not null)
            {
                if (isOpen && raise.IsPairOf(lower))
                {
                    return lower;
                }

                continue;
            }

            foreach (ControlFlowBranch branch in new[] { block.FallThroughSuccessor, block.ConditionalSuccessor }.OfType<ControlFlowBranch>())
            {
                CountChange? finallyLower = branch.FinallyRegions.Select(region => LowerIn(region, raise: raise)).FirstOrDefault(static change => change is not null);
                if (finallyLower is not null)
                {
                    if (isOpen && raise.IsPairOf(finallyLower))
                    {
                        return finallyLower;
                    }
                }
                else if (branch.Destination is { } destination)
                {
                    Follow(destination.Ordinal, isOpen: isOpen || branch.FinallyRegions.Any(region => StepsIn(region).Any(static step => step.IsCall)));
                }
            }
        }

        return null;

        void Follow(int block, bool isOpen)
        {
            if (seen.Add((block, isOpen)))
            {
                ways.Push((block, 0, isOpen));
            }
        }
    }

    // A throw in the block runs a finally block that lowers the count.
    private bool IsCovered(BasicBlock block, CountChange raise)
        => EnclosingTries(block).Any(region => region.Kind == ControlFlowRegionKind.TryAndFinally && LowerIn(region.NestedRegions[1], raise: raise) is not null);

    // The first blocks of the catch clauses that a throw in the block can reach.
    private IEnumerable<int> Handlers(BasicBlock block)
        => EnclosingTries(block)
            .Where(static region => region.Kind == ControlFlowRegionKind.TryAndCatch)
            .SelectMany(static region => region.NestedRegions.Skip(1))
            .Select(static region => region.FirstBlockOrdinal);

    // The try statements that hold the block in their try part, from the inside out. The regions of a lambda go on into
    // the method around it. A lambda runs at a time of its own, so the walk ends at the root of its graph.
    private IEnumerable<ControlFlowRegion> EnclosingTries(BasicBlock block)
    {
        for (ControlFlowRegion region = block.EnclosingRegion; region != _graph.Root && region.EnclosingRegion is { } parent; region = parent)
        {
            if (region.Kind == ControlFlowRegionKind.Try)
            {
                yield return parent;
            }
        }
    }

    private CountChange? LowerIn(ControlFlowRegion region, CountChange raise)
        => StepsIn(region).Select(static step => step.Change).OfType<CountChange>().FirstOrDefault(change => !change.IsRaise && raise.IsLoweredBy(change));

    private IEnumerable<Step> StepsIn(ControlFlowRegion region)
        => Enumerable.Range(region.FirstBlockOrdinal, count: region.LastBlockOrdinal - region.FirstBlockOrdinal + 1).SelectMany(index => _steps[index]);

    // The changes and the calls of a block in the order in which they run. A raise takes no other step, so it is no call here.
    private static ImmutableArray<Step> Steps(BasicBlock block, IReadOnlyDictionary<SyntaxNode, CountChange> changes)
    {
        ImmutableArray<Step>.Builder steps = ImmutableArray.CreateBuilder<Step>();
        foreach (IOperation operation in Operations(block))
        {
            bool isCall = operation is IInvocationOperation or IObjectCreationOperation or IFunctionPointerInvocationOperation or IDynamicInvocationOperation or IArrayElementReferenceOperation;
            bool isStep = isCall || operation is IIncrementOrDecrementOperation or ICompoundAssignmentOperation or ISimpleAssignmentOperation;
            CountChange? change = isStep && changes.TryGetValue(operation.Syntax, out CountChange? found) && found.Operation.Kind == operation.Kind ? found : null;
            if (change is not null || isCall)
            {
                steps.Add(new Step(change, IsCall: isCall && change is not { IsRaise: true }));
            }
        }

        return steps.ToImmutable();
    }

    private static IEnumerable<IOperation> Operations(BasicBlock block)
        => block.Operations.Concat(new[] { block.BranchValue }.OfType<IOperation>()).SelectMany(static operation => InOrder(operation));

    // The parts of an operation run before the operation.
    private static IEnumerable<IOperation> InOrder(IOperation operation)
        => operation.ChildOperations.SelectMany(static child => InOrder(child)).Append(operation);

    private readonly record struct Step(CountChange? Change, bool IsCall);
}
