using System.Collections.Immutable;
using System.Reflection.Metadata;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Aow.Analyzers;

/// <summary>
/// AOW0005: a test project refuses a listed SDL start outside SdlWindowTestHost, refuses every
/// P/Invoke into an SDL library, and refuses any other native import on any declaration outside
/// that host unless the library and the entry point are in the allow set. It also refuses
/// ComImport type declarations, Marshal pointer conversions, unmanaged function-pointer calls,
/// AssemblyLoadContext unmanaged loads and every NativeLibrary member outside that host
/// (issue 572). Product code is not checked.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SdlStartAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "AOW0005";

    private const string AllowSet = "The allow set for a listed SDL name on the SDL3 binding is SdlWindowTestHost.";

    /// <summary>The assembly name of the ppy.SDL3-CS package that supplies <c>SDL.SDL3</c>.</summary>
    public const string SdlBindingAssemblyName = "SDL3-CS";

    private const string PInvokeRefusal =
        "A DllImport or a LibraryImport whose library name contains SDL is refused in every test. "
        + "Any other DllImport or LibraryImport on any declaration is refused outside SdlWindowTestHost unless its library and entry point are in the native import allow set. "
        + "The entry point is the EntryPoint argument or the declared method symbol name, and a DllImport whose ExactSpelling is not true also matches the A and W forms. "
        + "A ComImport attribute on a type declaration is refused outside SdlWindowTestHost. "
        + "An override or a call of AssemblyLoadContext.LoadUnmanagedDll, or a call of LoadUnmanagedDllFromPath, is refused outside SdlWindowTestHost. "
        + "A call to any member of NativeLibrary is refused outside SdlWindowTestHost. "
        + "A call or a method reference to Marshal.GetDelegateForFunctionPointer or Marshal.GetFunctionPointerForDelegate is refused outside SdlWindowTestHost. "
        + "An invocation of an unmanaged function pointer is refused outside SdlWindowTestHost.";

    public static DiagnosticDescriptor Rule { get; } = new(
        id: DiagnosticId,
        title: "SDL starts in test code stay in SdlWindowTestHost, and an SDL native entry is refused",
        messageFormat: "Call to '{0}' is refused in test code. " + AllowSet + " " + PInvokeRefusal,
        category: "Reliability",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A test project refuses listed SDL starts on SDL.SDL3 in the assembly SDL3-CS outside SdlWindowTestHost. " + PInvokeRefusal + " Product code is not checked.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Rule];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (!IsTestProject(start.Options))
            {
                return;
            }

            // The verdict on a DllImport or a LibraryImport is read from the authored attribute.
            // The LibraryImport generator's implementation lives in a generated tree and is not
            // consulted, so a string parameter and a blittable signature get the same decision.
            FrameworkTypes types = FrameworkTypes.Read(start.Compilation);
            start.RegisterOperationAction(
                operationContext => AnalyzeOperation(operationContext, types),
                OperationKind.Invocation,
                OperationKind.MethodReference,
                OperationKind.FunctionPointerInvocation);
            start.RegisterSymbolAction(symbolContext => AnalyzeMethod(symbolContext, types), SymbolKind.Method);
        });
        context.RegisterCompilationAction(compilationContext =>
        {
            if (IsTestProject(compilationContext.Options))
            {
                AnalyzeImports(compilationContext);
            }
        });
    }

    private static bool IsTestProject(AnalyzerOptions options)
        => options.AnalyzerConfigOptionsProvider.GlobalOptions.TryGetValue("build_property.IsTestProject", out string? value)
            && value.Equals("true", comparisonType: StringComparison.OrdinalIgnoreCase);

    private static void AnalyzeImports(CompilationAnalysisContext context)
    {
        foreach (SyntaxTree tree in context.Compilation.SyntaxTrees)
        {
            if (IsGeneratedTree(tree))
            {
                continue;
            }

            SemanticModel model = context.Compilation.GetSemanticModel(tree);
            foreach (AttributeSyntax attribute in tree.GetRoot(context.CancellationToken).DescendantNodes().OfType<AttributeSyntax>())
            {
                AnalyzeAttribute(attribute, model: model, cancellationToken: context.CancellationToken, report: context.ReportDiagnostic);
            }
        }
    }

    private static void AnalyzeAttribute(
        AttributeSyntax attribute,
        SemanticModel model,
        CancellationToken cancellationToken,
        Action<Diagnostic> report)
    {
        SyntaxNode? declaration = attribute.Parent is AttributeListSyntax list ? list.Parent : null;
        ISymbol? declared = declaration is not null ? model.GetDeclaredSymbol(declaration, cancellationToken: cancellationToken) : null;
        if (KindOf(attribute, declared: declared, model: model, cancellationToken: cancellationToken) is not InteropAttributeKind kind)
        {
            return;
        }

        ISymbol? owner = declared ?? model.GetEnclosingSymbol(attribute.SpanStart, cancellationToken: cancellationToken);
        if (kind == InteropAttributeKind.ComImport)
        {
            if (declaration is TypeDeclarationSyntax && !IsInAllowedHost(owner))
            {
                string typeName = declared?.Name ?? "ComImport";
                report(Diagnostic.Create(Rule, location: attribute.GetLocation(), typeName));
            }

            return;
        }

        string defaultEntry = declared is IMethodSymbol method ? method.Name : "";
        string library = LibraryArgument(attribute, model: model, cancellationToken: cancellationToken) ?? "";
        string? entryArgument = NamedString(attribute, model: model, name: "EntryPoint", cancellationToken: cancellationToken);
        string entry = entryArgument is { Length: > 0 } ? entryArgument : defaultEntry;
        bool exact = kind == InteropAttributeKind.LibraryImport
            || NamedBool(attribute, model: model, name: "ExactSpelling", cancellationToken: cancellationToken) == true;
        AuthoredImport import = new(library, EntryPoint: entry, ExactSpelling: exact, Location: attribute.GetLocation());
        if (DecideImport(import, owner: owner) is Diagnostic diagnostic)
        {
            report(diagnostic);
        }
    }

    // A generated implementation is named .g.cs and starts with the auto-generated comment.
    // The authored tree is the one that carries the attribute.
    private static bool IsGeneratedTree(SyntaxTree tree)
    {
        string path = tree.FilePath;
        string text = tree.GetText().ToString();
        if (text.Length > 400)
        {
            text = text[..400];
        }

        return path.EndsWith(".g.cs", comparisonType: StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".generated.cs", comparisonType: StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".designer.cs", comparisonType: StringComparison.OrdinalIgnoreCase)
            || text.Contains("<auto-generated", comparisonType: StringComparison.OrdinalIgnoreCase);
    }

    private static void AnalyzeOperation(OperationAnalysisContext context, FrameworkTypes types)
    {
        if (context.Operation is IFunctionPointerInvocationOperation pointer)
        {
            if (IsUnmanagedFunctionPointer(pointer) && !IsAllowed(context.Operation))
            {
                context.ReportDiagnostic(Diagnostic.Create(Rule, location: context.Operation.Syntax.GetLocation(), "unmanaged function pointer"));
            }

            return;
        }

        if (RefusedRuntimeMethod(context.Operation, types) is IMethodSymbol native)
        {
            if (!IsAllowed(context.Operation))
            {
                context.ReportDiagnostic(Diagnostic.Create(Rule, location: context.Operation.Syntax.GetLocation(), native.Name));
            }

            return;
        }

        if (RefusedBinding(context.Operation) is not IMethodSymbol method || IsAllowed(context.Operation))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rule, location: context.Operation.Syntax.GetLocation(), method.Name));
    }

    // Symbol actions do not visit a local function. The operation action covers that call.
    // An import is not reported here. The authored syntax walk reports it. This action
    // reports only an unmanaged-load override, and it records no claim against the method.
    private static void AnalyzeMethod(SymbolAnalysisContext context, FrameworkTypes types)
    {
        if (context.Symbol is not IMethodSymbol method || method.MethodKind == MethodKind.LocalFunction)
        {
            return;
        }

        if (UnmanagedLoadOverride(method, types) is Diagnostic loadOverride)
        {
            context.ReportDiagnostic(loadOverride);
        }
    }

    private static Diagnostic? DecideImport(AuthoredImport import, ISymbol? owner)
    {
        bool allowed = IsInAllowedHost(owner)
            || IsAllowedImport(import.Library, import.EntryPoint, exactSpelling: import.ExactSpelling);
        return ContainsSdl(import.Library) || !allowed
            ? Diagnostic.Create(Rule, location: import.Location, import.EntryPoint)
            : null;
    }

    private static IMethodSymbol? RefusedBinding(IOperation operation)
    {
        IMethodSymbol? method = operation switch
        {
            IInvocationOperation invocation => invocation.TargetMethod,
            IMethodReferenceOperation reference => reference.Method,
            _ => null,
        };
        return method is not null && IsRefusedName(method.Name) && IsSdlBinding(method) ? method : null;
    }

    private static bool IsSdlBinding(IMethodSymbol method)
    {
        INamedTypeSymbol type = method.ContainingType;
        return type is
        {
            Name: "SDL3",
            ContainingAssembly.Name: SdlBindingAssemblyName,
            ContainingNamespace: { Name: "SDL", ContainingNamespace.IsGlobalNamespace: true },
        };
    }

    // Each row is one import test code already declares. The library text is the attribute
    // argument. The entry point is the name the binder resolves. A new import is refused until
    // a person adds a row.
    private static readonly AllowedImport[] s_allowedImports =
    [
        // The guard and the process-main probe read the Windows thread id.
        new("kernel32.dll", EntryPoint: "GetCurrentThreadId"),
        // The guard and the process-main probe read the Linux thread id.
        new("libc", EntryPoint: "gettid"),
        // The guard and the process-main probe read the Linux process id.
        new("libc", EntryPoint: "getpid"),
        // The guard and the process-main probe read the macOS main-thread flag.
        new("libc", EntryPoint: "pthread_main_np"),
        // The display probe reads the Windows monitor count.
        new("user32.dll", EntryPoint: "GetSystemMetrics"),
        // The display probe reads the macOS online display count.
        new("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics", EntryPoint: "CGGetOnlineDisplayList"),
        // The analyzer test harness sets the Windows error mode.
        new("kernel32.dll", EntryPoint: "SetErrorMode"),
    ];

    private static bool IsAllowedImport(string library, string entry, bool exactSpelling)
    {
        foreach (AllowedImport allowed in s_allowedImports)
        {
            if (!library.Equals(allowed.Library, comparisonType: StringComparison.Ordinal))
            {
                continue;
            }

            if (entry.Equals(allowed.EntryPoint, comparisonType: StringComparison.Ordinal))
            {
                return true;
            }

            // An inexact DllImport also binds the A and W forms of the stored entry point.
            // A LibraryImport binds the exact name, so this arm stays unused for that form.
            if (!exactSpelling
                && (entry.Equals(allowed.EntryPoint + "A", comparisonType: StringComparison.Ordinal)
                    || entry.Equals(allowed.EntryPoint + "W", comparisonType: StringComparison.Ordinal)))
            {
                return true;
            }
        }

        return false;
    }

    private static InteropAttributeKind? KindOf(AttributeSyntax attribute, ISymbol? declared, SemanticModel model, CancellationToken cancellationToken)
    {
        if (model.GetSymbolInfo(attribute, cancellationToken: cancellationToken).Symbol is IMethodSymbol constructor)
        {
            return KindFromType(constructor.ContainingType);
        }

        if (model.GetTypeInfo(attribute, cancellationToken: cancellationToken).Type is INamedTypeSymbol attributeType
            && attributeType.TypeKind != TypeKind.Error)
        {
            return KindFromType(attributeType);
        }

        if (declared is not null)
        {
            foreach (AttributeData data in declared.GetAttributes())
            {
                if (data.ApplicationSyntaxReference?.Span == attribute.Span
                    && data.AttributeClass is INamedTypeSymbol dataType
                    && dataType.TypeKind != TypeKind.Error)
                {
                    return KindFromType(dataType);
                }
            }
        }

        return null;
    }

    private static InteropAttributeKind? KindFromType(INamedTypeSymbol type)
        => IsInteropAttribute(type, name: "LibraryImportAttribute")
            ? InteropAttributeKind.LibraryImport
            : IsInteropAttribute(type, name: "DllImportAttribute")
                ? InteropAttributeKind.DllImport
                : IsInteropAttribute(type, name: "ComImportAttribute")
                    ? InteropAttributeKind.ComImport
                    : null;

    private static string? LibraryArgument(AttributeSyntax attribute, SemanticModel model, CancellationToken cancellationToken)
    {
        if (attribute.ArgumentList is null)
        {
            return null;
        }

        foreach (AttributeArgumentSyntax argument in attribute.ArgumentList.Arguments)
        {
            if (argument.NameEquals is not null)
            {
                continue;
            }

            Optional<object?> value = model.GetConstantValue(argument.Expression, cancellationToken: cancellationToken);
            return value.Value as string;
        }

        return null;
    }

    private static string? NamedString(AttributeSyntax attribute, SemanticModel model, string name, CancellationToken cancellationToken)
        => NamedConstant(attribute, model, name, cancellationToken) is string text && text.Length > 0 ? text : null;

    private static bool? NamedBool(AttributeSyntax attribute, SemanticModel model, string name, CancellationToken cancellationToken)
        => NamedConstant(attribute, model, name, cancellationToken) is bool exact ? exact : null;

    private static object? NamedConstant(AttributeSyntax attribute, SemanticModel model, string name, CancellationToken cancellationToken)
    {
        if (attribute.ArgumentList is null)
        {
            return null;
        }

        foreach (AttributeArgumentSyntax argument in attribute.ArgumentList.Arguments)
        {
            if (argument.NameEquals?.Name.Identifier.ValueText != name)
            {
                continue;
            }

            Optional<object?> value = model.GetConstantValue(argument.Expression, cancellationToken: cancellationToken);
            return value.HasValue ? value.Value : null;
        }

        return null;
    }

    private static bool IsInteropAttribute(INamedTypeSymbol type, string name)
        => type.Name == name
            && type.ContainingNamespace is
            {
                Name: "InteropServices",
                ContainingNamespace:
                {
                    Name: "Runtime",
                    ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true },
                },
            };

    private static bool ContainsSdl(string library)
        => library.Contains("SDL", comparisonType: StringComparison.OrdinalIgnoreCase);

    private static IMethodSymbol? RefusedRuntimeMethod(IOperation operation, FrameworkTypes types)
    {
        IMethodSymbol? method = operation switch
        {
            IInvocationOperation invocation => invocation.TargetMethod,
            IMethodReferenceOperation reference => reference.Method,
            _ => null,
        };
        return method is not null && (IsNativeLibrary(method, types) || IsMarshalPointerConversion(method, types) || IsAssemblyLoadContextLoad(method, types))
            ? method
            : null;
    }

    private static Diagnostic? UnmanagedLoadOverride(IMethodSymbol method, FrameworkTypes types)
        => IsUnmanagedLoadOverride(method, types) && !IsInAllowedHost(method)
            ? Diagnostic.Create(Rule, location: MethodLocation(method), method.Name)
            : null;

    private static bool IsUnmanagedLoadOverride(IMethodSymbol method, FrameworkTypes types)
    {
        for (IMethodSymbol? current = method.OverriddenMethod; current is not null; current = current.OverriddenMethod)
        {
            if (IsAssemblyLoadContextMember(current, types))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsAssemblyLoadContextLoad(IMethodSymbol method, FrameworkTypes types)
    {
        for (IMethodSymbol? current = method; current is not null; current = current.OverriddenMethod)
        {
            if (IsAssemblyLoadContextMember(current, types))
            {
                return true;
            }
        }

        return false;
    }

    // Matches every carrier of the framework metadata name in the compilation and its references.
    private static bool IsAssemblyLoadContextMember(IMethodSymbol method, FrameworkTypes types)
        => method.Name is "LoadUnmanagedDll" or "LoadUnmanagedDllFromPath"
            && MatchesAny(method.ContainingType, targets: types.AssemblyLoadContext);

    private static Location MethodLocation(IMethodSymbol method)
    {
        foreach (Location location in method.Locations)
        {
            if (location.IsInSource)
            {
                return location;
            }
        }

        return method.Locations.FirstOrDefault() ?? Location.None;
    }

    private static bool IsMarshalPointerConversion(IMethodSymbol method, FrameworkTypes types)
        => method.Name is "GetDelegateForFunctionPointer" or "GetFunctionPointerForDelegate"
            && MatchesAny(method.ContainingType, targets: types.Marshal);

    private static bool IsUnmanagedFunctionPointer(IFunctionPointerInvocationOperation invocation)
        => invocation.Target.Type is IFunctionPointerTypeSymbol functionPointer
            && functionPointer.Signature.CallingConvention != SignatureCallingConvention.Default;

    private static bool IsNativeLibrary(IMethodSymbol method, FrameworkTypes types)
        => MatchesAny(method.ContainingType, targets: types.NativeLibrary);

    private static bool MatchesAny(INamedTypeSymbol? candidate, ImmutableArray<INamedTypeSymbol> targets)
    {
        if (candidate is null)
        {
            return false;
        }

        foreach (INamedTypeSymbol target in targets)
        {
            if (SymbolEqualityComparer.Default.Equals(candidate, target))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsRefusedName(string name) => name is
        "SDL_Init" or
        "SDL_InitSubSystem" or
        "SDL_VideoInit" or
        "SDL_AudioInit" or
        "SDL_CreateWindow" or
        "SDL_CreateWindowWithProperties" or
        "SDL_CreatePopupWindow" or
        "SDL_CreateWindowAndRenderer" or
        "SDL_CreateRenderer" or
        "SDL_CreateRendererWithProperties" or
        "SDL_CreateGPURenderer" or
        "SDL_ShowMessageBox" or
        "SDL_ShowSimpleMessageBox" or
        "SDL_OpenAudioDevice" or
        "SDL_OpenAudioDeviceStream" or
        "SDL_LoadObject" or
        "SDL_LoadFunction" or
        "SDL_UnloadObject";

    // Listed names on the SDL3 binding, NativeLibrary members, native imports outside the allow
    // set, Marshal pointer conversions and unmanaged function-pointer calls are allowed only
    // inside Aow.Game.Tests.SdlWindowTestHost in the assembly Aow.Game.Tests. An SDL P/Invoke is
    // refused there too. A window-test attribute does not allow a call.
    private static bool IsAllowed(IOperation operation)
    {
        ISymbol? enclosing = operation.SemanticModel?.GetEnclosingSymbol(operation.Syntax.SpanStart);
        return IsInAllowedHost(enclosing);
    }

    private static bool IsInAllowedHost(ISymbol? start)
    {
        for (ISymbol? symbol = start; symbol is not null; symbol = symbol.ContainingSymbol)
        {
            if (symbol is INamedTypeSymbol type && IsSdlWindowTestHost(type))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsSdlWindowTestHost(INamedTypeSymbol type)
        => type is
        {
            Name: "SdlWindowTestHost",
            ContainingAssembly.Name: "Aow.Game.Tests",
            ContainingNamespace:
            {
                Name: "Tests",
                ContainingNamespace:
                {
                    Name: "Game",
                    ContainingNamespace: { Name: "Aow", ContainingNamespace.IsGlobalNamespace: true },
                },
            },
        };

    private enum InteropAttributeKind
    {
        DllImport,
        LibraryImport,
        ComImport,
    }

    private readonly record struct AuthoredImport(string Library, string EntryPoint, bool ExactSpelling, Location Location);

    private readonly record struct AllowedImport(string Library, string EntryPoint);

    // Every carrier of each framework metadata name in the compilation and its references is
    // collected, so an ambiguous name refuses calls on any carrier.
    private readonly record struct FrameworkTypes(
        ImmutableArray<INamedTypeSymbol> NativeLibrary,
        ImmutableArray<INamedTypeSymbol> Marshal,
        ImmutableArray<INamedTypeSymbol> AssemblyLoadContext)
    {
        public static FrameworkTypes Read(Compilation compilation) => new(
            compilation.GetTypesByMetadataName("System.Runtime.InteropServices.NativeLibrary"),
            Marshal: compilation.GetTypesByMetadataName("System.Runtime.InteropServices.Marshal"),
            AssemblyLoadContext: compilation.GetTypesByMetadataName("System.Runtime.Loader.AssemblyLoadContext"));
    }
}
