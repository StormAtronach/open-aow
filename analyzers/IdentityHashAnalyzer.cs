using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Aow.Analyzers;

/// <summary>
/// AOW0004: product code takes no identity hash, apart from the sites the allow list names
/// (issue 417). An identity hash comes from a sequence of the thread that asks for it, so its
/// value depends on the runtime, the thread and every hash taken before, and on nothing in the
/// game. Game behavior reads the address stand-in (<c>ObjectAddress</c>) instead, and this rule
/// keeps identity hashes out of product code. An allow list entry that matches no site is
/// reported as stale, so the list only shrinks.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class IdentityHashAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "AOW0004";

    /// <summary>The property of a diagnostic that carries the documentation id of the member that takes the hash.</summary>
    public const string MemberProperty = "Member";

    /// <summary>The property of a diagnostic that carries the key whose identity hash the site takes.</summary>
    public const string KeyProperty = "Key";

    /// <summary>The property of a diagnostic that carries the <see cref="IdentityHashUse"/>.</summary>
    public const string UseProperty = "Use";

    private const string Description = "A hashed collection, a hashing LINQ operator or a hash call whose key hashes by identity takes the next value of the thread's identity hash sequence, a value that depends on the runtime and not on the game (issue 417). Key the table by a value, by an index or by a field on the object, or name the site in IdentityHashAllowList.csv with the reason it stays. An entry that matches no site is stale.";

    public static DiagnosticDescriptor Rule { get; } = new(
        id: DiagnosticId,
        title: "Take no identity hash",
        messageFormat: "{0} in '{1}' hashes '{2}', whose hash is an identity hash or throws (the allow list has no line '{3}')",
        category: "Design",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description);

    public static DiagnosticDescriptor StaleRule { get; } = new(
        id: DiagnosticId,
        title: "An identity hash allow list entry matches no site",
        messageFormat: "The allow list entry '{0}' matches no identity hash site: delete its line",
        category: "Design",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description,
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    public static DiagnosticDescriptor MalformedRule { get; } = new(
        id: DiagnosticId,
        title: "An identity hash allow list line names no site",
        messageFormat: "The allow list line '{0}' names no site: write 'member,key,reason'",
        category: "Design",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description,
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Rule, StaleRule, MalformedRule];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(compilationContext =>
        {
            (ImmutableArray<IdentityHashAllowEntry> entries, ImmutableArray<IdentityHashMalformedLine> malformed)
                = IdentityHashRules.ParseAllowList(compilationContext.Options.AdditionalFiles, compilationContext.CancellationToken);
            ImmutableHashSet<IdentityHashSite> allowed = [.. entries.Select(entry => entry.Site)];
            ConcurrentDictionary<IdentityHashSite, bool> seen = new();
            compilationContext.RegisterOperationAction(
                operationContext => Analyze(operationContext, allowed: allowed, seen: seen),
                OperationKind.ObjectCreation,
                OperationKind.CollectionExpression,
                OperationKind.Invocation,
                OperationKind.PropertyReference);
            compilationContext.RegisterCompilationEndAction(endContext => ReportStale(endContext, entries: entries, seen: seen));
            compilationContext.RegisterCompilationEndAction(endContext => ReportMalformed(endContext, malformed: malformed));
        });
    }

    private static void Analyze(OperationAnalysisContext context, ImmutableHashSet<IdentityHashSite> allowed, ConcurrentDictionary<IdentityHashSite, bool> seen)
    {
        context.CancellationToken.ThrowIfCancellationRequested();
        if (IdentityHashRules.Classify(context.Operation) is not (ITypeSymbol key, IdentityHashUse use))
        {
            return;
        }
        ISymbol? member = context.Operation.SemanticModel is SemanticModel model
            ? EnumConversionRules.DeclaringMember(model, node: context.Operation.Syntax) ?? context.ContainingSymbol
            : context.ContainingSymbol;
        IdentityHashSite site = new(member is null ? "" : EngineBoundaryRules.Id(member), Key: IdentityHashRules.KeyName(key));
        if (allowed.Contains(site))
        {
            seen[site] = true;
            return;
        }
        ImmutableDictionary<string, string?> properties = ImmutableDictionary<string, string?>.Empty
            .Add(MemberProperty, site.Member)
            .Add(KeyProperty, site.Key)
            .Add(UseProperty, use.ToString());
        context.ReportDiagnostic(Diagnostic.Create(
            Rule,
            location: context.Operation.Syntax.GetLocation(),
            properties: properties,
            UseText(use),
            site.Member,
            site.Key,
            IdentityHashRules.FormatLine(site)));
    }

    private static string UseText(IdentityHashUse use) => use switch
    {
        IdentityHashUse.Table => "A hashed collection or a use of one",
        IdentityHashUse.Operator => "A hashing LINQ operator",
        IdentityHashUse.Call => "A hash call",
        _ => use.ToString(),
    };

    // Every product project receives the allow list, and an entry names a member of one project,
    // so only the compilation that declares the member reports the entry as stale.
    private static void ReportStale(CompilationAnalysisContext context, ImmutableArray<IdentityHashAllowEntry> entries, ConcurrentDictionary<IdentityHashSite, bool> seen)
    {
        foreach (IdentityHashAllowEntry entry in entries.Where(entry => !seen.ContainsKey(entry.Site) && Owns(context.Compilation, member: entry.Site.Member)))
        {
            context.ReportDiagnostic(Diagnostic.Create(StaleRule, location: entry.Location, IdentityHashRules.FormatLine(entry.Site) + entry.Reason));
        }
    }

    // Whether the member an entry names is declared in this compilation's source.
    private static bool Owns(Compilation compilation, string member)
        => DocumentationCommentId.GetFirstSymbolForDeclarationId(member, compilation: compilation) is ISymbol symbol
            && symbol.DeclaringSyntaxReferences.Length > 0
            && SymbolEqualityComparer.Default.Equals(symbol.ContainingAssembly, compilation.Assembly);

    private static void ReportMalformed(CompilationAnalysisContext context, ImmutableArray<IdentityHashMalformedLine> malformed)
    {
        foreach (IdentityHashMalformedLine line in malformed)
        {
            context.ReportDiagnostic(Diagnostic.Create(MalformedRule, location: line.Location, line.Line));
        }
    }
}
