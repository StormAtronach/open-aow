using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Aow.Analyzers;

/// <summary>
/// AOW0006: a method that raises a count and lowers the same count lowers it in a <c>finally</c>, or holds it in a
/// <c>using</c> scope, and no call stands between the raise and that block (issue 623). A throw between the two
/// otherwise leaves the count raised for the rest of the game. The holder of a count is kept, because a dropped one
/// leaves the count raised as well.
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
        messageFormat: "'{0}' raises a count that '{1}' lowers in the same method, and a call in between can throw: hold it in a using scope (HeldLock) or lower it in the finally block of a try that starts right after the raise",
        category: "Reliability",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A throw between the raise and the lower of a count leaves the count raised. The method holds the count in a using scope or lowers it in a finally block (issue 623).");

    public static DiagnosticDescriptor DroppedRule { get; } = new(
        id: DiagnosticId,
        title: "A raised count is given back in a finally block or by a holder",
        messageFormat: "'{0}' gives the holder of a raised count and nothing keeps it: hold it in a using scope, return it or store it, or call KeepRaised on it when the count stays raised (HeldLock)",
        category: "Reliability",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "The holder of a count is the way to lower it. A dropped holder leaves the count raised (issue 623).");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Rule, DroppedRule];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterOperationBlockAction(static blockContext =>
        {
            foreach (IBlockOperation block in blockContext.OperationBlocks.OfType<IBlockOperation>())
            {
                AnalyzeBody(blockContext, body: block);
            }
        });
    }

    private static void AnalyzeBody(OperationBlockAnalysisContext context, IBlockOperation body)
    {
        Dictionary<SyntaxNode, CountChange> changes = [];
        List<CountChange> dropped = [];
        foreach (IOperation operation in body.Descendants())
        {
            CountChange? change = Change(operation);
            if (change is not null)
            {
                changes[operation.Syntax] = change;
            }

            if (HolderUse.Of(operation, isRaise: change is { IsRaise: true }, body: body) is not { } use)
            {
                continue;
            }

            if (use.IsKept)
            {
                // The holder has its owner, so the raise needs no lower in this body.
                _ = changes.Remove(operation.Syntax);
                continue;
            }

            CountChange raise = (change ?? new CountChange(Key: null, Name: Name(operation), IsRaise: true, Operation: operation)) with { Holder = use.Local };
            changes[operation.Syntax] = raise;
            foreach (IOperation release in use.Releases)
            {
                changes[release.Syntax] = new CountChange(Key: null, Name: "Dispose", IsRaise: false, Operation: release) { Holder = use.Local };
            }

            if (use.Releases.IsEmpty)
            {
                dropped.Add(raise);
            }
        }

        if (!changes.Values.Any(static change => change.IsRaise))
        {
            return;
        }

        foreach (CountChange raise in dropped.Where(raise => !changes.Values.Any(change => !change.IsRaise && raise.IsLoweredBy(change) && raise.IsInFunctionOf(change))))
        {
            context.ReportDiagnostic(Diagnostic.Create(DroppedRule, location: raise.Operation.Syntax.GetLocation(), raise.Name));
        }

        foreach ((CountChange raise, CountChange lower) in HeldCountFlow.FindOpenRaises(context.GetControlFlowGraph(body), changes: changes))
        {
            context.ReportDiagnostic(Diagnostic.Create(Rule, location: raise.Operation.Syntax.GetLocation(), raise.Name, lower.Name));
        }
    }

    private static string Name(IOperation operation) => operation switch
    {
        IInvocationOperation invocation => invocation.TargetMethod.Name,
        IObjectCreationOperation { Type: { } type } => type.Name,
        _ => operation.Syntax.ToString(),
    };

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
}
