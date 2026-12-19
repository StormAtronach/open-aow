using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Aow.Analyzers.Tests;

public sealed class SdlStartTests
{
    private const string AllowedAssembly = "Aow.Game.Tests";

    private const string Header = """
        using System;
        using System.Runtime.InteropServices;
        using System.Runtime.Loader;

        [AttributeUsage(AttributeTargets.Method)]
        public class SdlWindowFactAttribute : Attribute;

        [AttributeUsage(AttributeTargets.Method)]
        public sealed class InstalledSdlWindowFactAttribute : SdlWindowFactAttribute;

        [AttributeUsage(AttributeTargets.Method)]
        public sealed class InstalledSdlWindowTheoryAttribute : Attribute;

        """;

    [Fact]
    public async Task ADirectCallIsRefusedInATestProject()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static class Tests
            {
                public static void Run()
                {
                    _ = SDL.SDL3.SDL_Init(0);
                }
            }
            """));
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(SdlStartAnalyzer.DiagnosticId, diagnostic.Id);
        string message = diagnostic.GetMessage();
        Assert.Contains("SDL_Init", message, comparisonType: StringComparison.Ordinal);
        Assert.Contains(
            "The allow set for a listed SDL name on the SDL3 binding is SdlWindowTestHost.",
            message,
            comparisonType: StringComparison.Ordinal);
        Assert.DoesNotContain("[SdlWindowFact]", message, comparisonType: StringComparison.Ordinal);
        Assert.DoesNotContain("[InstalledSdlWindowFact]", message, comparisonType: StringComparison.Ordinal);
        Assert.DoesNotContain("[InstalledSdlWindowTheory]", message, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProductCodeIsNotChecked()
        => Assert.Empty(await CheckAsync("""
            public static partial class Native
            {
                [LibraryImport("SDL3", EntryPoint = "SDL_Init")]
                public static partial uint Start(uint flags);

                public static void Run()
                {
                    _ = Start(0);
                    _ = SDL.SDL3.SDL_Init(0);
                }
            }
            """, testProject: false));

    [Fact]
    public async Task SdlWindowTestHostIsAllowed()
        => Assert.Empty(await CheckAsync("""
            namespace Aow.Game.Tests
            {
                public static class SdlWindowTestHost
                {
                    public static void Run()
                    {
                        _ = SDL.SDL3.SDL_Init(0);
                        _ = SDL.SDL3.SDL_CreateWindow("OpenAoW", w: 1, h: 1);
                        _ = SDL.SDL3.SDL_LoadObject("SDL3");
                        _ = SDL.SDL3.SDL_LoadFunction(0, "SDL_Init");
                        SDL.SDL3.SDL_UnloadObject(0);
                    }
                }
            }
            """, assemblyName: AllowedAssembly));

    [Fact]
    public async Task ASdlWindowFactBodyIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static class Tests
            {
                [SdlWindowFact]
                public static void Run()
                {
                    _ = SDL.SDL3.SDL_Init(0);
                }
            }
            """));
        Assert.Contains("SDL_Init", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnInstalledSdlWindowFactBodyIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static class Tests
            {
                [InstalledSdlWindowFact]
                public static void Run()
                {
                    _ = SDL.SDL3.SDL_CreateWindow("OpenAoW", w: 1, h: 1);
                }
            }
            """));
        Assert.Contains("SDL_CreateWindow", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnInstalledSdlWindowTheoryBodyIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static class Tests
            {
                [InstalledSdlWindowTheory]
                public static void Run()
                {
                    _ = SDL.SDL3.SDL_Init(0);
                }
            }
            """));
        Assert.Contains("SDL_Init", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALocalHelperIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static class Tests
            {
                [SdlWindowFact]
                public static void Run()
                {
                    Helper();
                    void Helper()
                    {
                        _ = SDL.SDL3.SDL_Init(0);
                    }
                }
            }
            """));
        Assert.Contains("SDL_Init", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALambdaIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static class Tests
            {
                [SdlWindowFact]
                public static void Run()
                {
                    Action start = () => _ = SDL.SDL3.SDL_Init(0);
                    start();
                }
            }
            """));
        Assert.Contains("SDL_Init", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task AMethodGroupIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static class Tests
            {
                public static void Run()
                {
                    Func<uint, bool> start = SDL.SDL3.SDL_Init;
                    _ = start(0);
                }
            }
            """));
        Assert.Contains("SDL_Init", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADllImportOfARefusedEntryPointIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static class Native
            {
                [DllImport("SDL3", EntryPoint = "SDL_CreateWindow")]
                public static extern nint Open(string title);

                public static void Run() => Open("title");
            }
            """));
        Assert.Contains("SDL_CreateWindow", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADllImportOfAnySdlEntryPointIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static class Native
            {
                [DllImport("SDL3", EntryPoint = "SDL_GetVersion")]
                public static extern void Version();

                public static void Run() => Version();
            }
            """));
        Assert.Contains("SDL_GetVersion", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALibraryImportOfAnSdlLibraryIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static partial class Native
            {
                [LibraryImport("SDL3", EntryPoint = "SDL_Init")]
                public static partial uint Start(uint flags);

                public static void Run() => Start(0);
            }
            """));
        Assert.Contains("SDL_Init", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains(
            "is refused in every test.",
            diagnostic.GetMessage(),
            comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALibraryImportUnderARenamedAliasIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            namespace NativeProbe
            {
                using Import = System.Runtime.InteropServices.LibraryImportAttribute;

                public static partial class Native
                {
                    [Import("SDL3", EntryPoint = "SDL_Init")]
                    public static partial uint Start(uint flags);

                    public static void Run() => Start(0);
                }
            }
            """));
        Assert.Contains("SDL_Init", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALibraryImportOfAConstantLibraryNameIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static partial class Native
            {
                private const string Library = "SDL3";

                [LibraryImport(Library, EntryPoint = "SDL_Init")]
                public static partial uint Start(uint flags);

                public static void Run() => Start(0);
            }
            """));
        Assert.Contains("SDL_Init", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ANativeLibraryExportOfAnSdlLibraryIsRefused()
    {
        ImmutableArray<Diagnostic> diagnostics = await CheckAsync("""
            public static class Tests
            {
                public static void Run()
                {
                    nint handle = NativeLibrary.Load("SDL3");
                    _ = NativeLibrary.GetExport(handle, "SDL_CreateRenderer");
                    _ = NativeLibrary.GetExport(NativeLibrary.Load("SDL2"), "SDL_GetError");
                }
            }
            """);
        Assert.Equal(4, diagnostics.Length);
        Assert.Contains("Load", diagnostics[0].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("GetExport", diagnostics[1].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("GetExport", diagnostics[2].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("Load", diagnostics[3].GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADllImportLocalFunctionIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static class Tests
            {
                public static void Run()
                {
                    [DllImport("SDL3", EntryPoint = "SDL_Init")]
                    static extern uint Start(uint flags);

                    _ = Start(0);
                }
            }
            """));
        Assert.Contains("SDL_Init", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADllImportUnderARenamedAliasIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            namespace NativeProbe
            {
                using Import = System.Runtime.InteropServices.DllImportAttribute;

                public static class Native
                {
                    [Import("SDL3", EntryPoint = "SDL_Init")]
                    public static extern uint Start(uint flags);

                    public static void Run() => Start(0);
                }
            }
            """));
        Assert.Contains("SDL_Init", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFieldHandleIsRefused()
    {
        ImmutableArray<Diagnostic> diagnostics = await CheckAsync("""
            public static class Tests
            {
                private static readonly nint Handle = NativeLibrary.Load("SDL3");

                public static void Run()
                {
                    _ = NativeLibrary.GetExport(Handle, "SDL_Init");
                }
            }
            """);
        Assert.Equal(2, diagnostics.Length);
        Assert.Contains("Load", diagnostics[0].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("GetExport", diagnostics[1].GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task APropertyHandleIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static class Tests
            {
                public static nint Handle => NativeLibrary.Load("SDL3");

                public static void Run()
                {
                    _ = Handle;
                }
            }
            """));
        Assert.Contains("Load", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task AHelperHandleIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static class Tests
            {
                public static nint Open() => NativeLibrary.Load("kernel32.dll");

                public static void Run()
                {
                    _ = Open();
                }
            }
            """));
        Assert.Contains("Load", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADllImportResolverIsRefused()
    {
        ImmutableArray<Diagnostic> diagnostics = await CheckAsync("""
            public static class Tests
            {
                public static void Run()
                {
                    NativeLibrary.SetDllImportResolver(typeof(Tests).Assembly, Resolve);
                }

                private static nint Resolve(string library, System.Reflection.Assembly assembly, DllImportSearchPath? search)
                    => NativeLibrary.Load("SDL3");
            }
            """);
        Assert.Equal(2, diagnostics.Length);
        Assert.Contains("SetDllImportResolver", diagnostics[0].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("Load", diagnostics[1].GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ANativeLibraryCallInsideSdlWindowTestHostIsAllowed()
        => Assert.Empty(await CheckAsync("""
            namespace Aow.Game.Tests
            {
                public static class SdlWindowTestHost
                {
                    public static void Run()
                    {
                        _ = NativeLibrary.Load("SDL3");
                    }
                }
            }
            """, assemblyName: AllowedAssembly));

    [Fact]
    public async Task ATopLevelDllImportLocalFunctionIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await Harness.DiagnosticsAsync(
            """
            using System.Runtime.InteropServices;

            [DllImport("SDL3", EntryPoint = "SDL_Init")]
            static extern uint Start(uint flags);

            _ = Start(0);
            """,
            analyzer: new SdlStartAnalyzer(),
            testProject: true,
            outputKind: OutputKind.ConsoleApplication));
        Assert.Contains("SDL_Init", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADllImportInsideSdlWindowTestHostIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            namespace Aow.Game.Tests
            {
                public static class SdlWindowTestHost
                {
                    [DllImport("SDL3", EntryPoint = "SDL_Init")]
                    public static extern uint Start(uint flags);

                    public static void Run() => Start(0);
                }
            }
            """, assemblyName: AllowedAssembly));
        Assert.Contains("SDL_Init", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALibraryImportOfANonSdlLibraryIsNotRefused()
        => Assert.Empty(await CheckAsync("""
            public static partial class Native
            {
                [LibraryImport("kernel32.dll")]
                public static partial uint GetCurrentThreadId();

                public static void Run() => GetCurrentThreadId();
            }
            """));

    [Fact]
    public async Task ABindingQueryIsNotRefused()
        => Assert.Empty(await CheckAsync("""
            public static class Tests
            {
                public static void Run()
                {
                    _ = SDL.SDL3.SDL_GetError();
                }
            }
            """));

    [Fact]
    public async Task ALoaderEntryPointIsRefused()
    {
        ImmutableArray<Diagnostic> diagnostics = await CheckAsync("""
            public static class Native
            {
                [DllImport("kernel32.dll")]
                private static extern nint LoadLibraryA(nint fileName);

                [DllImport("kernel32.dll")]
                private static extern nint LoadLibraryW(nint fileName);

                [DllImport("kernel32.dll")]
                private static extern nint LoadLibraryExA(nint fileName, nint file, uint flags);

                [DllImport("kernel32.dll")]
                private static extern nint LoadLibraryExW(nint fileName, nint file, uint flags);

                [DllImport("kernel32.dll")]
                private static extern nint GetProcAddress(nint module, nint name);

                [DllImport("kernel32.dll")]
                private static extern nint GetModuleHandleA(nint name);

                [DllImport("kernel32.dll")]
                private static extern nint GetModuleHandleW(nint name);

                [DllImport("libdl.so.2")]
                private static extern nint dlopen(nint fileName, int flags);

                [DllImport("libdl.so.2")]
                private static extern nint dlsym(nint handle, nint symbol);

                [DllImport("libdl.so.2")]
                private static extern nint dlmopen(nint id, nint fileName, int flags);
            }
            """);
        Assert.Equal(10, diagnostics.Length);
        Assert.Contains("LoadLibraryA", diagnostics[0].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("LoadLibraryW", diagnostics[1].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("LoadLibraryExA", diagnostics[2].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("LoadLibraryExW", diagnostics[3].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("GetProcAddress", diagnostics[4].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("GetModuleHandleA", diagnostics[5].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("GetModuleHandleW", diagnostics[6].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("dlopen", diagnostics[7].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("dlsym", diagnostics[8].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("dlmopen", diagnostics[9].GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALibraryImportOfALoaderEntryPointIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static partial class Native
            {
                [LibraryImport("kernel32.dll", EntryPoint = "LoadLibraryW")]
                private static partial nint Open();
            }
            """));
        Assert.Contains("LoadLibraryW", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADllImportOfALoaderEntryPointIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static class Native
            {
                [DllImport("kernel32.dll", EntryPoint = "GetProcAddress")]
                private static extern nint Lookup(nint module, nint name);
            }
            """));
        Assert.Contains("GetProcAddress", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALoaderMethodNameWithAnotherEntryPointIsAllowed()
        => Assert.Empty(await CheckAsync("""
            public static class Native
            {
                [DllImport("kernel32.dll", EntryPoint = "GetCurrentThreadId")]
                private static extern uint LoadLibraryW();
            }
            """));

    [Fact]
    public async Task AnSdlLoaderOnTheBindingIsRefused()
    {
        ImmutableArray<Diagnostic> diagnostics = await CheckAsync("""
            public static class Tests
            {
                public static void Run()
                {
                    nint handle = SDL.SDL3.SDL_LoadObject("SDL3");
                    _ = SDL.SDL3.SDL_LoadFunction(handle, "SDL_Init");
                    SDL.SDL3.SDL_UnloadObject(handle);
                }
            }
            """);
        Assert.Equal(3, diagnostics.Length);
        Assert.Contains("SDL_LoadObject", diagnostics[0].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("SDL_LoadFunction", diagnostics[1].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("SDL_UnloadObject", diagnostics[2].GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task AMarshalFunctionPointerConversionIsRefused()
    {
        ImmutableArray<Diagnostic> diagnostics = await CheckAsync("""
            public static class Tests
            {
                private delegate uint InitDelegate(uint flags);

                public static void Run()
                {
                    InitDelegate viaMarshal = Marshal.GetDelegateForFunctionPointer<InitDelegate>(0);
                    Func<nint, InitDelegate> group = Marshal.GetDelegateForFunctionPointer<InitDelegate>;
                    nint pointer = Marshal.GetFunctionPointerForDelegate(viaMarshal);
                    _ = pointer;
                    _ = group;
                }
            }
            """);
        Assert.Equal(3, diagnostics.Length);
        Assert.Contains("GetDelegateForFunctionPointer", diagnostics[0].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("GetDelegateForFunctionPointer", diagnostics[1].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("GetFunctionPointerForDelegate", diagnostics[2].GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnUnmanagedFunctionPointerCallIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static class Tests
            {
                public static unsafe void Run(delegate* unmanaged<uint, uint> start)
                {
                    _ = start(0);
                }
            }
            """));
        Assert.Contains("unmanaged function pointer", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task AManagedFunctionPointerCallIsAllowed()
        => Assert.Empty(await CheckAsync("""
            public static class Tests
            {
                public static unsafe void Run(delegate* managed<uint, uint> start)
                {
                    _ = start(0);
                }
            }
            """));

    [Fact]
    public async Task ASameNamedHostInAnotherNamespaceIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            namespace Other
            {
                public static class SdlWindowTestHost
                {
                    public static void Run()
                    {
                        _ = SDL.SDL3.SDL_Init(0);
                    }
                }
            }
            """, assemblyName: AllowedAssembly));
        Assert.Contains("SDL_Init", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASameNamedHostInAnotherAssemblyIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            namespace Aow.Game.Tests
            {
                public static class SdlWindowTestHost
                {
                    public static void Run()
                    {
                        _ = SDL.SDL3.SDL_Init(0);
                    }
                }
            }
            """));
        Assert.Contains("SDL_Init", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALoaderInsideTheAllowedHostIsAllowed()
        => Assert.Empty(await CheckAsync("""
            namespace Aow.Game.Tests
            {
                public static partial class SdlWindowTestHost
                {
                    [DllImport("kernel32.dll", EntryPoint = "LoadLibraryW")]
                    private static extern nint Open(nint fileName);

                    [LibraryImport("libdl.so.2", EntryPoint = "dlopen")]
                    private static partial nint DlOpen(nint fileName, int flags);

                    public static unsafe void Run(delegate* unmanaged<uint, uint> start)
                    {
                        _ = Open(0);
                        _ = DlOpen(0, 1);
                        InitDelegate viaMarshal = Marshal.GetDelegateForFunctionPointer<InitDelegate>(0);
                        _ = start(0);
                        _ = viaMarshal(0);
                    }

                    private delegate uint InitDelegate(uint flags);
                }
            }
            """, assemblyName: AllowedAssembly));

    [Fact]
    public async Task AMissingEntryPointBindsTheMethodName()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static class Native
            {
                [DllImport("kernel32.dll")]
                private static extern nint LoadLibrary(nint fileName);
            }
            """));
        Assert.Contains("LoadLibrary", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnEntryPointArgumentBindsThatName()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static class Native
            {
                [DllImport("kernel32.dll", EntryPoint = "LoadLibraryEx")]
                private static extern nint Open(nint fileName, nint file, uint flags);
            }
            """));
        Assert.Contains("LoadLibraryEx", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.DoesNotContain("Open", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnExactSpellingImportBindsOnlyTheGivenName()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static class Native
            {
                [DllImport("kernel32.dll", EntryPoint = "LoadLibrary", ExactSpelling = true)]
                private static extern nint Open(nint fileName);

                [DllImport("kernel32.dll", ExactSpelling = true)]
                private static extern uint GetCurrentThreadId();
            }
            """));
        Assert.Contains("LoadLibrary", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnInexactSpellingImportBindsTheSuffixedForms()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static class Native
            {
                [DllImport("kernel32.dll", EntryPoint = "GetModuleHandle", ExactSpelling = false)]
                private static extern nint Open(nint name);
            }
            """));
        Assert.Contains("GetModuleHandle", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACharSetAnsiImportIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static class Native
            {
                [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
                private static extern nint LoadLibrary(nint fileName);
            }
            """));
        Assert.Contains("LoadLibrary", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACharSetUnicodeImportIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static class Native
            {
                [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
                private static extern nint LoadLibraryEx(nint fileName, nint file, uint flags);
            }
            """));
        Assert.Contains("LoadLibraryEx", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACharSetAutoImportIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static class Native
            {
                [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
                private static extern nint GetModuleHandleEx(nint name);
            }
            """));
        Assert.Contains("GetModuleHandleEx", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnOrdinalEntryPointIsRefused()
    {
        ImmutableArray<Diagnostic> diagnostics = await CheckAsync("""
            public static partial class Native
            {
                [DllImport("kernel32.dll", EntryPoint = "#1", ExactSpelling = true)]
                private static extern nint ByOrdinal();

                [LibraryImport("kernel32.dll", EntryPoint = "#2")]
                private static partial nint AlsoOrdinal();

                [DllImport("kernel32.dll", EntryPoint = "#no")]
                private static extern nint NotAnOrdinal();
            }
            """);
        Assert.Equal(3, diagnostics.Length);
        Assert.Contains("#1", diagnostics[0].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("#2", diagnostics[1].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("#no", diagnostics[2].GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("LoadLibrary")]
    [InlineData("LoadLibraryEx")]
    [InlineData("LoadPackagedLibrary")]
    [InlineData("GetModuleHandle")]
    [InlineData("GetModuleHandleEx")]
    [InlineData("GetProcAddress")]
    [InlineData("GetProcAddressForCaller")]
    [InlineData("ResolveDelayLoadedAPI")]
    [InlineData("ResolveDelayLoadsFromDll")]
    [InlineData("LdrLoadDll")]
    [InlineData("LdrLoadEnclaveModule")]
    [InlineData("LoadEnclaveImage")]
    [InlineData("LdrGetDllHandle")]
    [InlineData("LdrGetDllHandleEx")]
    [InlineData("LdrGetDllHandleByName")]
    [InlineData("LdrGetDllHandleByMapping")]
    [InlineData("LdrGetProcedureAddress")]
    [InlineData("LdrGetProcedureAddressEx")]
    [InlineData("LdrGetProcedureAddressForCaller")]
    [InlineData("LdrResolveDelayLoadedAPI")]
    [InlineData("LdrResolveDelayLoadsFromDll")]
    [InlineData("dlopen")]
    [InlineData("dlmopen")]
    [InlineData("dlsym")]
    [InlineData("dlvsym")]
    [InlineData("__libc_dlopen_mode")]
    [InlineData("dlopen_from")]
    [InlineData("NSAddImage")]
    [InlineData("NSAddLibrary")]
    [InlineData("NSAddLibraryWithSearching")]
    [InlineData("NSLinkModule")]
    [InlineData("NSLookupSymbolInImage")]
    [InlineData("NSLookupSymbolInModule")]
    [InlineData("NSAddressOfSymbol")]
    [InlineData("NSCreateObjectFileImageFromFile")]
    [InlineData("NSCreateObjectFileImageFromMemory")]
    [InlineData("CFBundleLoadExecutable")]
    [InlineData("CFBundleLoadExecutableAndReturnError")]
    [InlineData("CFBundleGetFunctionPointerForName")]
    [InlineData("CFBundleGetFunctionPointersForNames")]
    [InlineData("CFBundleGetDataPointerForName")]
    [InlineData("CFBundleGetDataPointersForNames")]
    [InlineData("_dyld_lookup_and_bind")]
    [InlineData("_dyld_lookup_and_bind_with_hint")]
    [InlineData("_dyld_lookup_and_bind_fully")]
    public async Task ALoaderEntryIsRefused(string entry)
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync($$"""
            public static class Native
            {
                [DllImport("probe.dll")]
                private static extern nint {{entry}}(nint value);
            }
            """));
        Assert.Contains(entry, diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALibraryImportOfLoadPackagedLibraryIsRefused()
    {
        ImmutableArray<Diagnostic> diagnostics = await CheckAsync("""
            public static partial class Native
            {
                [LibraryImport("kernel32.dll", EntryPoint = "LoadPackagedLibrary")]
                private static partial nint LoadIt(nint name, uint reserved);

                [LibraryImport("kernel32.dll")]
                private static partial nint LoadPackagedLibrary(nint name, uint reserved);
            }
            """);
        Assert.Equal(2, diagnostics.Length);
        Assert.Contains("LoadPackagedLibrary", diagnostics[0].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("LoadPackagedLibrary", diagnostics[1].GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAssemblyLoadContextLoadOverrideIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public sealed class Probe : AssemblyLoadContext
            {
                protected override IntPtr LoadUnmanagedDll(string unmanagedDllName) => IntPtr.Zero;
            }
            """));
        Assert.Contains("LoadUnmanagedDll", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALoadUnmanagedDllCallIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public sealed class Probe : AssemblyLoadContext
            {
                public IntPtr Run(string name) => LoadUnmanagedDll(name);
            }
            """));
        Assert.Contains("LoadUnmanagedDll", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALoadUnmanagedDllFromPathCallIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public sealed class Probe : AssemblyLoadContext
            {
                public IntPtr Run(string path) => LoadUnmanagedDllFromPath(path);
            }
            """));
        Assert.Contains("LoadUnmanagedDllFromPath", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASameNamedLoadOnAnotherTypeIsNotRefused()
        => Assert.Empty(await CheckAsync("""
            public static class MyLoadContext
            {
                public static nint LoadUnmanagedDll(string name) => 0;

                public static nint LoadUnmanagedDllFromPath(string path) => 0;

                public static void Run()
                {
                    _ = LoadUnmanagedDll("SDL3");
                    _ = LoadUnmanagedDllFromPath("SDL3");
                }
            }
            """));

    [Fact]
    public async Task AnAssemblyLoadContextLoadInsideTheHostIsAllowed()
        => Assert.Empty(await CheckAsync("""
            namespace Aow.Game.Tests
            {
                public sealed class SdlWindowTestHost : AssemblyLoadContext
                {
                    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName) => IntPtr.Zero;

                    public IntPtr Run(string path) => LoadUnmanagedDllFromPath(path);
                }
            }
            """, assemblyName: AllowedAssembly));

    [Fact]
    public async Task ASameShapedBindingInAnotherAssemblyIsNotRefused()
        => Assert.Empty(await CheckAsync("""
            public static class Tests
            {
                public static void Run()
                {
                    _ = SDL.SDL3.SDL_Init(0);
                }
            }
            """, bindingAssemblyName: "LookAlike"));

    [Fact]
    public async Task AStringLibraryImportOutsideTheAllowSetIsRefusedAndOneInsideItIsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await CheckAsync("""
            public static partial class Native
            {
                [LibraryImport("kernel32.dll", EntryPoint = "LoadLibrary", StringMarshalling = StringMarshalling.Utf8)]
                public static partial nint WindowsOutside(string file);

                [LibraryImport("libc", EntryPoint = "dlopen", StringMarshalling = StringMarshalling.Utf8)]
                public static partial nint UnixOutside(string file, int flags);

                [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf8)]
                public static partial uint GetCurrentThreadId(string ignored);

                [LibraryImport("libc", EntryPoint = "getpid", StringMarshalling = StringMarshalling.Utf8)]
                public static partial int UnixInside(string ignored);
            }
            """);
        Assert.Equal(2, diagnostics.Length);
        Assert.Contains("LoadLibrary", diagnostics[0].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("dlopen", diagnostics[1].GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ABlittableLibraryImportOutsideTheAllowSetIsRefusedAndOneInsideItIsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await CheckAsync("""
            public static partial class Native
            {
                [LibraryImport("kernel32.dll", EntryPoint = "LoadLibrary")]
                public static partial nint WindowsOutside(nint file);

                [LibraryImport("libc", EntryPoint = "dlopen")]
                public static partial nint UnixOutside(nint file, int flags);

                [LibraryImport("kernel32.dll")]
                public static partial uint GetCurrentThreadId();

                [LibraryImport("libc", EntryPoint = "getpid")]
                public static partial int UnixInside();
            }
            """);
        Assert.Equal(2, diagnostics.Length);
        Assert.Contains("LoadLibrary", diagnostics[0].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("dlopen", diagnostics[1].GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADllImportOutsideTheAllowSetIsRefusedAndOneInsideItIsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await CheckAsync("""
            public static class Native
            {
                [DllImport("kernel32.dll", EntryPoint = "LoadLibrary")]
                private static extern nint WindowsOutside(nint file);

                [DllImport("libc", EntryPoint = "dlopen")]
                private static extern nint UnixOutside(nint file, int flags);

                [DllImport("kernel32.dll")]
                private static extern uint GetCurrentThreadId();

                [DllImport("libc", EntryPoint = "getpid")]
                private static extern int UnixInside();
            }
            """);
        Assert.Equal(2, diagnostics.Length);
        Assert.Contains("LoadLibrary", diagnostics[0].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("dlopen", diagnostics[1].GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnUnderscoreSpellingIsOutsideTheAllowSet()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static class Native
            {
                [DllImport("libc", EntryPoint = "_getpid")]
                private static extern int Underscore();
            }
            """));
        Assert.Contains("_getpid", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnInexactAllowSetEntryMatchesTheSuffixedForms()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static class Native
            {
                [DllImport("kernel32.dll", EntryPoint = "GetCurrentThreadIdA")]
                private static extern uint ThreadA();

                [DllImport("kernel32.dll", EntryPoint = "GetCurrentThreadIdW", ExactSpelling = false)]
                private static extern uint ThreadW();

                [DllImport("kernel32.dll", EntryPoint = "GetCurrentThreadIdW", ExactSpelling = true)]
                private static extern uint ThreadExact();

                [DllImport("libc", EntryPoint = "getpidA")]
                private static extern int PidA();
            }
            """));
        Assert.Contains("GetCurrentThreadIdW", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnotherLibrarySpellingIsOutsideTheAllowSet()
    {
        ImmutableArray<Diagnostic> diagnostics = await CheckAsync("""
            public static class Native
            {
                [DllImport("kernel32")]
                private static extern uint GetCurrentThreadId();

                [DllImport("KERNEL32.DLL", EntryPoint = "GetCurrentThreadId")]
                private static extern uint ThreadId();
            }
            """);
        Assert.Equal(2, diagnostics.Length);
        Assert.Contains("GetCurrentThreadId", diagnostics[0].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("GetCurrentThreadId", diagnostics[1].GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task AStringSdlLibraryImportIsRefusedUnderTheAllowSetRule()
    {
        ImmutableArray<Diagnostic> diagnostics = await CheckAsync("""
            public static partial class Native
            {
                [LibraryImport("SDL3", EntryPoint = "SDL_Init", StringMarshalling = StringMarshalling.Utf8)]
                public static partial int Start(string driver);
            }

            namespace Aow.Game.Tests
            {
                public static partial class SdlWindowTestHost
                {
                    [LibraryImport("SDL3", EntryPoint = "SDL_Init", StringMarshalling = StringMarshalling.Utf8)]
                    public static partial int Start(string driver);
                }
            }
            """, assemblyName: AllowedAssembly);
        Assert.Equal(2, diagnostics.Length);
        Assert.Contains("SDL_Init", diagnostics[0].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("SDL_Init", diagnostics[1].GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACharacterSetDoesNotRemoveAnAllowSetEntry()
        => Assert.Empty(await CheckAsync("""
            public static class Native
            {
                [DllImport("kernel32.dll", EntryPoint = "GetCurrentThreadId", CharSet = CharSet.Ansi)]
                private static extern uint ThreadAnsi();

                [DllImport("kernel32.dll", EntryPoint = "GetCurrentThreadId", CharSet = CharSet.Unicode)]
                private static extern uint ThreadUnicode();

                [DllImport("kernel32.dll", EntryPoint = "GetCurrentThreadId", CharSet = CharSet.Auto)]
                private static extern uint ThreadAuto();
            }
            """));

    [Fact]
    public async Task AnOperatorDllImportOutsideTheAllowSetIsRefused()
    {
        ImmutableArray<Diagnostic> diagnostics = await CheckAsync("""
            public readonly struct ProbeInt
            {
                [DllImport("kernel32.dll", EntryPoint = "LoadLibraryW")]
                public static extern ProbeInt operator +(ProbeInt left, ProbeInt right);

                [DllImport("kernel32.dll")]
                public static extern ProbeInt operator -(ProbeInt left, ProbeInt right);
            }
            """);
        Assert.Equal(2, diagnostics.Length);
        Assert.Contains("LoadLibraryW", diagnostics[0].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("op_Subtraction", diagnostics[1].GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task AConversionOperatorDllImportOutsideTheAllowSetIsRefused()
    {
        ImmutableArray<Diagnostic> diagnostics = await CheckAsync("""
            public readonly struct ProbeInt
            {
                [DllImport("kernel32.dll", EntryPoint = "LoadLibraryW")]
                public static extern explicit operator int(ProbeInt value);

                [DllImport("kernel32.dll")]
                public static extern implicit operator long(ProbeInt value);
            }
            """);
        Assert.Equal(2, diagnostics.Length);
        Assert.Contains("LoadLibraryW", diagnostics[0].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("op_Implicit", diagnostics[1].GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAllowSetOperatorDllImportIsAccepted()
        => Assert.Empty(await CheckAsync("""
            public readonly struct ProbeInt
            {
                [DllImport("kernel32.dll", EntryPoint = "GetCurrentThreadId")]
                public static extern ProbeInt operator +(ProbeInt left, ProbeInt right);

                [DllImport("libc", EntryPoint = "getpid")]
                public static extern explicit operator int(ProbeInt value);
            }
            """));

    [Fact]
    public async Task AnOperatorDllImportOfAnSdlLibraryIsRefused()
    {
        ImmutableArray<Diagnostic> diagnostics = await CheckAsync("""
            public readonly struct ProbeInt
            {
                [DllImport("SDL3", EntryPoint = "SDL_Init")]
                public static extern ProbeInt operator +(ProbeInt left, ProbeInt right);
            }

            namespace Aow.Game.Tests
            {
                public static class SdlWindowTestHost
                {
                    public readonly struct HostInt
                    {
                        [DllImport("SDL3", EntryPoint = "SDL_Init")]
                        public static extern HostInt operator +(HostInt left, HostInt right);
                    }
                }
            }
            """, assemblyName: AllowedAssembly);
        Assert.Equal(2, diagnostics.Length);
        Assert.Contains("SDL_Init", diagnostics[0].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("SDL_Init", diagnostics[1].GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task APropertyAccessorDllImportOutsideTheAllowSetIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            public static class Native
            {
                public static extern int Handle
                {
                    [DllImport("kernel32.dll", EntryPoint = "LoadLibraryW")]
                    get;
                }
            }
            """));
        Assert.Contains("LoadLibraryW", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task AComImportInterfaceOutsideTheHostIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            [ComImport]
            [Guid("11111111-2222-3333-4444-555555555555")]
            [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            public interface IProbeNative
            {
                int SdlInit(uint flags);
            }
            """));
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains("IProbeNative", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task AComImportClassOutsideTheHostIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            [ComImport]
            [Guid("66666666-7777-4888-8999-000000000000")]
            public class ProbeNativeClass
            {
            }
            """));
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains("ProbeNativeClass", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task AComImportUnderARenamedAliasIsRefused()
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync("""
            namespace NativeProbe
            {
                using Com = System.Runtime.InteropServices.ComImportAttribute;

                [Com]
                [Guid("11111111-2222-3333-4444-555555555555")]
                public interface IAliasedNative
                {
                }
            }
            """));
        Assert.Contains("IAliasedNative", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task AComImportInsideTheHostIsAllowed()
        => Assert.Empty(await CheckAsync("""
            namespace Aow.Game.Tests
            {
                public static class SdlWindowTestHost
                {
                    [ComImport]
                    [Guid("11111111-2222-3333-4444-555555555555")]
                    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
                    private interface IHostNative
                    {
                        int SdlInit(uint flags);
                    }

                    [ComImport]
                    [Guid("66666666-7777-4888-8999-000000000000")]
                    private class HostNativeClass
                    {
                    }
                }
            }
            """, assemblyName: AllowedAssembly));

    // Proves that ComImport is matched only in System.Runtime.InteropServices, not by unqualified attribute name.
    [Fact]
    public async Task ACustomComImportAttributeInAnotherNamespaceIsNotRefused()
        => Assert.Empty(await CheckAsync("""
            namespace CustomInterop
            {
                [AttributeUsage(AttributeTargets.Class | AttributeTargets.Interface)]
                public sealed class ComImportAttribute : Attribute;

                [ComImport]
                public interface ICustomNative
                {
                }
            }
            """));

    // Proves the ambiguous metadata-name shape: a referenced look-alike assembly defines
    // System.Runtime.InteropServices.NativeLibrary under an extern alias alongside the runtime
    // assembly, and calls on both carriers are refused.
    [Fact]
    public async Task AnAmbiguousNativeLibraryMetadataNameRefusesBothTheFrameworkAndLookAlikeCarriers()
    {
        MetadataReference lookAlike = Harness.CompileLibrary(
            "LookAlikeNativeLibrary",
            source: """
                namespace System.Runtime.InteropServices
                {
                    public static class NativeLibrary
                    {
                        public static nint Load(string libraryName) => 0;
                    }
                }
                """,
            aliases: ["LookAlike"]);
        ImmutableArray<Diagnostic> diagnostics = await CheckAsync(
            """
            public static class Tests
            {
                public static void Run()
                {
                    _ = NativeLibrary.Load("SDL3");
                    _ = LookAlike::System.Runtime.InteropServices.NativeLibrary.Load("SDL3");
                }
            }
            """,
            externAlias: "LookAlike",
            extraReferences: [lookAlike]);
        Assert.Equal(2, diagnostics.Length);
        Assert.Contains("Load", diagnostics[0].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("Load", diagnostics[1].GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    // Proves the ambiguous metadata-name shape: a referenced look-alike assembly defines
    // System.Runtime.InteropServices.Marshal under an extern alias alongside the runtime
    // assembly, and pointer conversions on both carriers are refused.
    [Fact]
    public async Task AnAmbiguousMarshalMetadataNameRefusesBothTheFrameworkAndLookAlikeCarriers()
    {
        MetadataReference lookAlike = Harness.CompileLibrary(
            "LookAlikeMarshal",
            source: """
                namespace System.Runtime.InteropServices
                {
                    public static class Marshal
                    {
                        public static TDelegate GetDelegateForFunctionPointer<TDelegate>(nint ptr) where TDelegate : notnull => default!;
                    }
                }
                """,
            aliases: ["LookAlike"]);
        ImmutableArray<Diagnostic> diagnostics = await CheckAsync(
            """
            public static class Tests
            {
                private delegate uint InitDelegate(uint flags);

                public static void Run()
                {
                    _ = Marshal.GetDelegateForFunctionPointer<InitDelegate>(0);
                    _ = LookAlike::System.Runtime.InteropServices.Marshal.GetDelegateForFunctionPointer<InitDelegate>(0);
                }
            }
            """,
            externAlias: "LookAlike",
            extraReferences: [lookAlike]);
        Assert.Equal(2, diagnostics.Length);
        Assert.Contains("GetDelegateForFunctionPointer", diagnostics[0].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("GetDelegateForFunctionPointer", diagnostics[1].GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    // Proves the ambiguous metadata-name shape: a referenced look-alike assembly defines
    // System.Runtime.Loader.AssemblyLoadContext under an extern alias alongside the runtime
    // assembly, and unmanaged-load overrides and calls on both carriers are refused.
    [Fact]
    public async Task AnAmbiguousAssemblyLoadContextMetadataNameRefusesBothTheFrameworkAndLookAlikeCarriers()
    {
        MetadataReference lookAlike = Harness.CompileLibrary(
            "LookAlikeAssemblyLoadContext",
            source: """
                namespace System.Runtime.Loader
                {
                    public class AssemblyLoadContext
                    {
                        protected virtual nint LoadUnmanagedDll(string unmanagedDllName) => 0;

                        protected nint LoadUnmanagedDllFromPath(string unmanagedDllPath) => 0;
                    }
                }
                """,
            aliases: ["LookAlike"]);
        ImmutableArray<Diagnostic> diagnostics = await CheckAsync(
            """
            public sealed class RealProbe : AssemblyLoadContext
            {
                protected override IntPtr LoadUnmanagedDll(string unmanagedDllName) => IntPtr.Zero;

                public IntPtr Run(string path) => LoadUnmanagedDllFromPath(path);
            }

            public sealed class LookAlikeProbe : LookAlike::System.Runtime.Loader.AssemblyLoadContext
            {
                protected override nint LoadUnmanagedDll(string unmanagedDllName) => 0;

                public nint Run(string path) => LoadUnmanagedDllFromPath(path);
            }
            """,
            externAlias: "LookAlike",
            extraReferences: [lookAlike]);
        Assert.Equal(4, diagnostics.Length);
        Assert.Contains("LoadUnmanagedDll", diagnostics[0].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("LoadUnmanagedDllFromPath", diagnostics[1].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("LoadUnmanagedDll", diagnostics[2].GetMessage(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("LoadUnmanagedDllFromPath", diagnostics[3].GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    // Proves only the namespace arm: same-named NativeLibrary and Marshal types in another
    // namespace are not matched by the framework metadata-name lookup.
    [Fact]
    public async Task SameNamedFrameworkTypesInAnotherNamespaceAreNotRefused()
        => Assert.Empty(await CheckAsync("""
            namespace CustomInterop
            {
                public static class NativeLibrary
                {
                    public static nint Load(string libraryName) => 0;
                }

                public static class Marshal
                {
                    public static TDelegate GetDelegateForFunctionPointer<TDelegate>(nint ptr) where TDelegate : notnull => default!;
                }

                public static class Tests
                {
                    private delegate uint InitDelegate(uint flags);

                    public static void Run()
                    {
                        _ = NativeLibrary.Load("SDL3");
                        _ = Marshal.GetDelegateForFunctionPointer<InitDelegate>(0);
                    }
                }
            }
            """));

    private const string SdlBindingSource = """
        namespace SDL
        {
            public static class SDL3
            {
                public static bool SDL_Init(uint flags) => true;
                public static bool SDL_CreateWindow(string title, int w, int h) => true;
                public static nint SDL_LoadObject(string fileName) => 0;
                public static nint SDL_LoadFunction(nint handle, string name) => 0;
                public static void SDL_UnloadObject(nint handle) { }
                public static string SDL_GetError() => "";
            }
        }
        """;

    private static async Task<ImmutableArray<Diagnostic>> CheckAsync(
        string body,
        bool testProject = true,
        string? assemblyName = null,
        string? bindingAssemblyName = null,
        string? externAlias = null,
        ImmutableArray<MetadataReference> extraReferences = default)
    {
        string bindingName = bindingAssemblyName ?? SdlStartAnalyzer.SdlBindingAssemblyName;
        MetadataReference binding = Harness.CompileLibrary(bindingName, source: SdlBindingSource);
        ImmutableArray<MetadataReference> references = extraReferences.IsDefaultOrEmpty
            ? [binding]
            : [binding, .. extraReferences];
        string prefix = externAlias is null ? Header : $"extern alias {externAlias};\n{Header}";
        return await Harness.DiagnosticsAsync(
            prefix + body,
            analyzer: new SdlStartAnalyzer(),
            testProject: testProject,
            assemblyName: assemblyName,
            references: references);
    }
}
