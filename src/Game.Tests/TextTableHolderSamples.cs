using System.Runtime.CompilerServices;

namespace Aow.Game.Tests;

// Fold 10 samples. The walk classifies a holder from its type. An unrecognized holder has no
// reader and answers unknown. The census skips values on generic definitions and
// compiler-generated types and reports unread text as unknown in the guard. Each fact runs the
// guard over its holders and requires the exact failures.
public sealed partial class TextTableTests
{
    [Fact]
    public void AnUnrecognizedHolderIsUnknown()
    {
        AssertFailures(
            typeof(HolderShapes.Indirect),
            "Weak is an unknown shape",
            "Row is an unknown shape",
            "Local is an unknown shape",
            "Box is an unknown shape");
        Assert.True(HolderShapes.Indirect.Weak.TryGetTarget(out IEnumerable<int>? target));
        Assert.Same(HolderShapes.Targets.Numbers, target);
    }

    [Fact]
    public void AnUnreadTextDeclarationIsUnknown()
    {
        AssertFailures(
            typeof(HolderShapes.GeneratedShapes),
            "Words is an unknown shape",
            "ThrowingWords is an unknown shape");
        AssertFailures(typeof(HolderShapes.OpenShapes<>), "Words is an unknown shape");
    }

#pragma warning disable CS0169, CS0649, IDE0044, IDE0051, IDE0052
    private static class HolderShapes
    {
        // The strong reference that keeps each weak target alive. Not a root of any fact.
        internal static class Targets
        {
            internal static readonly IEnumerable<int> Numbers = new ReaderShapes.CaptionedNumbers();
        }

        internal sealed record IndirectRow(string Name, WeakReference<IEnumerable<int>> Live);

        // Holders the walk does not recognize, each over a value with text. AsyncLocal over a
        // closed no-text element is the control.
        internal static class Indirect
        {
            internal static readonly WeakReference<IEnumerable<int>> Weak = new(Targets.Numbers);
            internal static readonly IndirectRow Row = new(Name: "shown", Live: Weak);
            internal static readonly AsyncLocal<IEnumerable<int>> Local = new() { Value = Targets.Numbers };
            internal static readonly StrongBox<IEnumerable<int>> Box = new(Targets.Numbers);
            internal static readonly AsyncLocal<int> Counter = new() { Value = 1 };
        }

        [CompilerGenerated]
        internal static class GeneratedShapes
        {
            internal static readonly string[] Words = [""];

            internal static string[] ThrowingWords => throw new InvalidOperationException("The walk ran a getter of a compiler-generated type.");
        }

        internal static class OpenShapes<T>
        {
            internal static readonly string[] Words = [""];
        }
    }
#pragma warning restore CS0169, CS0649, IDE0044, IDE0051, IDE0052
}
