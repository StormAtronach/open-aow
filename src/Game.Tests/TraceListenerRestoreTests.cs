using System.Collections;
using System.Diagnostics;
using System.Reflection;
using Aow.Game.Draw.Images;

namespace Aow.Game.Tests;

// Disposing an older restore before the newer one waits, and a second dispose does nothing.
// The listeners and the image-class list end as they were.
public sealed class TraceListenerRestoreTests
{
    [Fact]
    public void TraceListenerRestoreOutOfOrderLeavesTheListenersInPlace()
    {
        TraceListener[] before = [.. Trace.Listeners.Cast<TraceListener>()];
        try
        {
            IDisposable outer = TraceListenerRestore.Install(static _ => { });
            IDisposable inner = TraceListenerRestore.Install(static _ => { });
            outer.Dispose();
            inner.Dispose();
            outer.Dispose();
            Assert.Equal(before, [.. Trace.Listeners.Cast<TraceListener>()]);
        }
        finally
        {
            foreach (TraceListener listener in Trace.Listeners.Cast<TraceListener>().ToArray())
            {
                if (!before.Contains(listener))
                {
                    Trace.Listeners.Remove(listener);
                }
            }

            foreach (TraceListener listener in before)
            {
                if (!Trace.Listeners.Contains(listener))
                {
                    _ = Trace.Listeners.Add(listener);
                }
            }
        }
    }

    [Fact]
    public void ImageClassListRestoreOutOfOrderLeavesTheListInPlace()
    {
        List<LibraryImageClass> original = ImageLibraries.LibraryImageClasses;
        try
        {
            IDisposable outer = ImageClassListRestore.Replace([]);
            IDisposable inner = ImageClassListRestore.Replace([]);
            outer.Dispose();
            inner.Dispose();
            outer.Dispose();
            Assert.Same(original, ImageLibraries.LibraryImageClasses);
        }
        finally
        {
            if (!ReferenceEquals(ImageLibraries.LibraryImageClasses, original))
            {
                ImageLibraries.LibraryImageClasses = original;
            }
        }
    }

    // A restore that throws on the newer scope still runs the older restore. The first failure
    // is the result.
    [Fact]
    public void AFailedRestoreStillRunsTheOlderScope()
    {
        object registry = new();
        bool outerRestored = false;
        IDisposable outer = OrderedRestore.Push(registry, install: static () => { }, restore: () => outerRestored = true);
        IDisposable inner = OrderedRestore.Push(
            registry,
            install: static () => { },
            restore: static () => throw new InvalidOperationException("The newer restore fails."));
        try
        {
            outer.Dispose();
            Exception? thrown = null;
            try
            {
                inner.Dispose();
            }
            catch (Exception exception)
            {
                thrown = exception;
            }

            Assert.NotNull(thrown);
            Assert.True(outerRestored);
        }
        finally
        {
            ClearRestoreStack(registry);
        }
    }

    private static void ClearRestoreStack(object registry)
    {
        FieldInfo? field = typeof(OrderedRestore).GetField(name: "s_stacks", bindingAttr: BindingFlags.Static | BindingFlags.NonPublic);
        if (field?.GetValue(null) is IDictionary stacks)
        {
            stacks.Remove(registry);
        }
    }
}
