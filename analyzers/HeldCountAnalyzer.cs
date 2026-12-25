using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Aow.Analyzers;

/// <summary>
/// AOW0006: a method that raises a count and lowers the same count lowers it in a <c>finally</c>, or holds it in a
/// <c>using</c> scope (issue 623). A throw between the two otherwise leaves the count raised for the rest of the game.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class HeldCountAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "AOW0006";

    // The words that start or end the name of a member that raises a count, with the words of its counterpart.
    private static readonly ImmutableArray<(string Raise, string Lower)> s_pairs = [("Lock", "Unlock"), ("Begin", "End"), ("Disable", "Enable")];

    public static DiagnosticDescriptor Rule { get; } = new(
        id: DiagnosticId,
        title: "A raised count is given back in a finally block or by a holder",
        messageFormat: "'{0}' raises a count that '{1}' lowers in the same method: hold it in a using scope (HeldLock) or lower it in a finally block",
        category: "Reliability",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A throw between the raise and the lower of a count leaves the count raised. The method holds the count in a using scope or lowers it in a finally block (issue 623).");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Rule];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterOperationBlockAction(static blockContext =>
        {
            foreach (IOperation block in blockContext.OperationBlocks)
            {
                AnalyzeBody(blockContext, body: block);
            }
        });
    }

    // A lambda and a local function run at a time of their own, so each is a body of its own.
    private static void AnalyzeBody(OperationBlockAnalysisContext context, IOperation body)
    {
        List<CountChange> raises = [];
        List<CountChange> lowers = [];
        Stack<IOperation> open = new(body.ChildOperations.Reverse());
        while (open.TryPop(out IOperation? operation))
        {
            if (operation is IAnonymousFunctionOperation or ILocalFunctionOperation)
            {
                AnalyzeBody(context, body: operation);
                continue;
            }

            if (Change(operation) is { } change)
            {
                (change.IsRaise ? raises : lowers).Add(change);
            }

            foreach (IOperation child in operation.ChildOperations.Reverse())
            {
                open.Push(child);
            }
        }

        foreach (IGrouping<string, CountChange> group in raises.GroupBy(static change => change.Key))
        {
            CountChange raise = group.MinBy(static change => change.Operation.Syntax.SpanStart)!;
            List<CountChange> matching = [.. lowers.Where(change => change.Key == group.Key && change.Operation.Syntax.SpanStart > raise.Operation.Syntax.SpanStart && !AreAlternatives(raise.Operation, other: change.Operation, body: body))];
            if (matching.Count != 0 && !matching.Exists(change => IsInFinally(change.Operation, body: body)))
            {
                context.ReportDiagnostic(Diagnostic.Create(Rule, location: raise.Operation.Syntax.GetLocation(), raise.Name, matching[0].Name));
            }
        }
    }

    private static CountChange? Change(IOperation operation) => operation switch
    {
        IIncrementOrDecrementOperation step when Member(step.Target) is { } member => OfMember(operation, member: member, isRaise: step.Kind == OperationKind.Increment),
        ICompoundAssignmentOperation { OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract } assignment when IsOne(assignment.Value) && Member(assignment.Target) is { } member
            => OfMember(operation, member: member, isRaise: assignment.OperatorKind == BinaryOperatorKind.Add),
        ISimpleAssignmentOperation assignment when Member(assignment.Target) is { } member && StepOf(assignment.Value, member: member) is { } isRaise
            => OfMember(operation, member: member, isRaise: isRaise),
        IInvocationOperation { TargetMethod: { Parameters.IsEmpty: true } method } => OfMethod(operation, method: method),
        _ => null,
    };

    private static CountChange OfMember(IOperation operation, ISymbol member, bool isRaise)
        => new(member.ToDisplayString(), Name: member.Name, IsRaise: isRaise, Operation: operation);

    // The counterpart is a member of the same type or of a base of it. SynchronizeBegin and SynchronizeEnd carry
    // the word at the end of the name, LockBusy and UnlockBusy at the start.
    private static CountChange? OfMethod(IOperation operation, IMethodSymbol method)
    {
        foreach ((string raise, string lower) in s_pairs)
        {
            foreach ((string word, string counterpart, bool isRaise) in new[] { (raise, lower, true), (lower, raise, false) })
            {
                if (Counterpart(method.Name, word: word, counterpart: counterpart) is { } name && HasMember(method.ContainingType, name: name))
                {
                    string raiseName = isRaise ? method.Name : name;
                    return new CountChange($"{method.ContainingType.OriginalDefinition.ToDisplayString()}.{raiseName}", Name: method.Name, IsRaise: isRaise, Operation: operation);
                }
            }
        }

        return null;
    }

    private static string? Counterpart(string name, string word, string counterpart)
        => name.StartsWith(word, comparisonType: StringComparison.Ordinal) && (name.Length == word.Length || char.IsUpper(name[word.Length])) ? counterpart + name[word.Length..]
        : name.EndsWith(word, comparisonType: StringComparison.Ordinal) ? name[..^word.Length] + counterpart
        : null;

    private static bool HasMember(INamedTypeSymbol type, string name)
    {
        for (INamedTypeSymbol? current = type; current is not null; current = current.BaseType)
        {
            if (current.GetMembers(name).Any(static member => member is IMethodSymbol { Parameters.IsEmpty: true }))
            {
                return true;
            }
        }

        return false;
    }

    // A local count ends with its method, so only a field or a property counts. The name tells a count from
    // a position that a parser moves forward and back.
    private static ISymbol? Member(IOperation target) => target switch
    {
        IFieldReferenceOperation field when IsCountName(field.Field.Name) => field.Field.OriginalDefinition,
        IPropertyReferenceOperation { Arguments.IsEmpty: true } property when IsCountName(property.Property.Name) => property.Property.OriginalDefinition,
        _ => null,
    };

    private static bool IsCountName(string name)
        => name.Contains("lock", comparisonType: StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("count", comparisonType: StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("counter", comparisonType: StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("depth", comparisonType: StringComparison.OrdinalIgnoreCase);

    private static bool IsOne(IOperation value) => Unconverted(value).ConstantValue is { HasValue: true, Value: 1 };

    // The form of a narrow count: the member takes a conversion of itself plus or minus one.
    private static bool? StepOf(IOperation value, ISymbol member)
        => Unconverted(value) is IBinaryOperation { OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract } step
            && IsOne(step.RightOperand)
            && SymbolEqualityComparer.Default.Equals(Member(Unconverted(step.LeftOperand)), y: member)
            ? step.OperatorKind == BinaryOperatorKind.Add
            : null;

    private static IOperation Unconverted(IOperation operation)
    {
        IOperation current = operation;
        while (current is IConversionOperation conversion)
        {
            current = conversion.Operand;
        }

        return current;
    }

    private static bool IsInFinally(IOperation operation, IOperation body)
    {
        for (IOperation current = operation; current != body && current.Parent is { } parent; current = parent)
        {
            if (parent is ITryOperation attempt && attempt.Finally == current)
            {
                return true;
            }
        }

        return false;
    }

    // One run of the method takes one branch of an if or one case of a switch. A try block and its catch are no
    // alternatives, because the catch runs after a part of the block.
    private static bool AreAlternatives(IOperation operation, IOperation other, IOperation body)
    {
        for (IOperation current = operation; current != body && current.Parent is { } parent; current = parent)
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

    private sealed record CountChange(string Key, string Name, bool IsRaise, IOperation Operation);
}
