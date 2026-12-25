using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Aow.Analyzers;

/// <summary>A raise or a lower of a count. The key names the member of the count, and the holder is the local that Dispose gives it back through.</summary>
internal sealed record CountChange(string? Key, string Name, bool IsRaise, IOperation Operation)
{
    public ILocalSymbol? Holder { get; init; }

    /// <summary>The lower gives back the count of this raise.</summary>
    public bool IsLoweredBy(CountChange lower)
        => (Key is not null && Key == lower.Key) || (Holder is not null && SymbolEqualityComparer.Default.Equals(Holder, y: lower.Holder));

    /// <summary>The lower comes after this raise, and one run of the method can take both.</summary>
    public bool IsPairOf(CountChange lower)
        => lower.Operation.Syntax.SpanStart > Operation.Syntax.SpanStart && !AreAlternatives(Operation, other: lower.Operation);

    /// <summary>The two run in one function. A lambda and a local function run at a time of their own.</summary>
    public bool IsInFunctionOf(CountChange other) => FunctionOf(Operation) == FunctionOf(other.Operation);

    internal static IOperation? FunctionOf(IOperation operation)
    {
        IOperation? current = operation.Parent;
        while (current is not (null or IAnonymousFunctionOperation or ILocalFunctionOperation))
        {
            current = current.Parent;
        }

        return current;
    }

    // One run of the method takes one branch of an if or one case of a switch. A loop runs them after each other, as a
    // reader of a text does with its depth, and those are no pair. A try block and its catch are no alternatives,
    // because the catch runs after a part of the block.
    private static bool AreAlternatives(IOperation operation, IOperation other)
    {
        for (IOperation current = operation; current.Parent is { } parent; current = parent)
        {
            if (BranchBelow(parent, operation: other) is { } branch)
            {
                return branch != current && parent switch
                {
                    IConditionalOperation conditional => current != conditional.Condition && branch != conditional.Condition,
                    ISwitchOperation choice => current != choice.Value && branch != choice.Value,
                    _ => false,
                };
            }
        }

        return false;
    }

    // The child of the ancestor that holds the operation, or null when the ancestor does not hold it.
    private static IOperation? BranchBelow(IOperation ancestor, IOperation operation)
    {
        for (IOperation? current = operation; current is not null; current = current.Parent)
        {
            if (current.Parent == ancestor)
            {
                return current;
            }
        }

        return null;
    }
}

/// <summary>
/// What a body does with the holder that a raise returns. A kept holder has another owner: a using scope, a caller, a
/// field or a method that takes it. A holder in a local names its Dispose calls, and one without them is dropped.
/// </summary>
internal sealed record HolderUse(bool IsKept, ILocalSymbol? Local, ImmutableArray<IOperation> Releases)
{
    private const string HolderTypeName = "HeldLock";

    private static readonly HolderUse s_kept = new(IsKept: true, Local: null, Releases: []);
    private static readonly HolderUse s_dropped = new(IsKept: false, Local: null, Releases: []);

    /// <summary>The use of the holder that the operation gives, or null when it gives none.</summary>
    public static HolderUse? Of(IOperation operation, bool isRaise, IOperation body)
    {
        bool isHolder = operation is IInvocationOperation or IObjectCreationOperation && operation.Type is { } type && (IsHeldLock(type) || (isRaise && IsDisposable(type)));
        return !isHolder ? null : Taker(operation) switch
        {
            IExpressionStatementOperation => s_dropped,
            ISimpleAssignmentOperation { Target: IDiscardOperation } => s_dropped,
            ISimpleAssignmentOperation { Target: ILocalReferenceOperation local } => OfLocal(local.Local, body: body),
            IVariableInitializerOperation { Parent: IVariableDeclaratorOperation declarator } => IsUsing(declarator) ? s_kept : OfLocal(declarator.Symbol, body: body),
            _ => s_kept,
        };
    }

    // The operation that takes the value, past the conversions and the choices around it.
    private static IOperation? Taker(IOperation operation)
    {
        IOperation? taker = operation.Parent;
        while (taker is IConversionOperation or IConditionalOperation or ICoalesceOperation or IConditionalAccessOperation or ISwitchExpressionArmOperation or ISwitchExpressionOperation or IParenthesizedOperation)
        {
            taker = taker.Parent;
        }

        return taker;
    }

    private static bool IsUsing(IOperation declarator)
    {
        for (IOperation? current = declarator.Parent; current is IVariableDeclarationOperation or IVariableDeclarationGroupOperation or IUsingDeclarationOperation or IUsingOperation; current = current.Parent)
        {
            if (current is IUsingDeclarationOperation or IUsingOperation)
            {
                return true;
            }
        }

        return false;
    }

    // Each use of the local other than a Dispose of the same function, a test and an assignment to it hands the holder on.
    private static HolderUse OfLocal(ILocalSymbol local, IOperation body)
    {
        ImmutableArray<IOperation>.Builder releases = ImmutableArray.CreateBuilder<IOperation>();
        foreach (ILocalReferenceOperation reference in body.Descendants().OfType<ILocalReferenceOperation>().Where(reference => SymbolEqualityComparer.Default.Equals(reference.Local, y: local)))
        {
            if (CountChange.FunctionOf(reference) != DeclaringFunction(local, body: body))
            {
                return s_kept;
            }

            if (ReleaseOf(reference) is { } release)
            {
                releases.Add(release);
            }
            else if (!IsTestOrTarget(reference))
            {
                return s_kept;
            }
        }

        return new HolderUse(IsKept: false, Local: local, Releases: releases.ToImmutable());
    }

    private static IOperation? DeclaringFunction(ILocalSymbol local, IOperation body)
        => body.Descendants().OfType<IVariableDeclaratorOperation>().FirstOrDefault(declarator => SymbolEqualityComparer.Default.Equals(declarator.Symbol, y: local)) is { } declarator
            ? CountChange.FunctionOf(declarator)
            : null;

    private static IOperation? ReleaseOf(ILocalReferenceOperation reference)
    {
        IOperation value = reference;
        while (value.Parent is IConversionOperation conversion)
        {
            value = conversion;
        }

        return value.Parent switch
        {
            IInvocationOperation { TargetMethod.Name: "Dispose" } call when call.Instance == value => call,
            IConditionalAccessOperation { WhenNotNull: IInvocationOperation { TargetMethod.Name: "Dispose" } call } access when access.Operation == value => call,
            _ => null,
        };
    }

    private static bool IsTestOrTarget(ILocalReferenceOperation reference)
    {
        IOperation value = reference;
        while (value.Parent is IConversionOperation conversion)
        {
            value = conversion;
        }

        return value.Parent switch
        {
            IIsPatternOperation or IBinaryOperation => true,
            ISimpleAssignmentOperation assignment => assignment.Target == value,
            _ => false,
        };
    }

    private static bool IsHeldLock(ITypeSymbol type)
    {
        for (ITypeSymbol? current = type; current is not null; current = current.BaseType)
        {
            if (current.Name == HolderTypeName)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsDisposable(ITypeSymbol type)
        => type.SpecialType == SpecialType.System_IDisposable || type.AllInterfaces.Any(static contract => contract.SpecialType == SpecialType.System_IDisposable);
}
