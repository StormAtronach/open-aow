using System.Diagnostics;
using Aow.Game.Draw.Images;

namespace Aow.Game.Tests;

// A restore records the listeners or the image-class list it replaced. Dispose applies that
// restore only when this scope is the newest one, and then applies any older scope that was
// already disposed. A second dispose does nothing. Disposing an older scope first waits, so
// the registry ends as it was.
internal static class OrderedRestore
{
    private static readonly Dictionary<object, Stack<Scope>> s_stacks = [];

    public static IDisposable Push(object registry, Action install, Action restore)
    {
        Scope scope = new(registry, restore: restore);
        Stack(registry).Push(scope);
        try
        {
            install();
            return scope;
        }
        catch
        {
            scope.Dispose();
            throw;
        }
    }

    private static Stack<Scope> Stack(object registry)
    {
        if (!s_stacks.TryGetValue(registry, out Stack<Scope>? stack))
        {
            stack = new Stack<Scope>();
            s_stacks.Add(registry, stack);
        }

        return stack;
    }

    private sealed class Scope(object registry, Action restore) : IDisposable
    {
        private readonly Action _restore = restore;
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Stack<Scope> stack = Stack(registry);
            if (stack.Count == 0 || !ReferenceEquals(stack.Peek(), this))
            {
                return;
            }

            Exception? first = null;
            while (stack.Count > 0 && stack.Peek()._disposed)
            {
                Scope top = stack.Pop();
                try
                {
                    top._restore();
                }
                catch (Exception exception)
                {
                    first ??= exception;
                }
            }

            if (first is not null)
            {
                throw first;
            }
        }
    }
}

internal static class TraceListenerRestore
{
    private static readonly object s_registry = new();

    public static IDisposable Install(Action<string> record)
    {
        TraceListener[] removed = [.. Trace.Listeners.Cast<TraceListener>()];
        RecordingTraceListener added = new(record);
        return OrderedRestore.Push(
            s_registry,
            install: () =>
            {
                foreach (TraceListener listener in removed)
                {
                    Trace.Listeners.Remove(listener);
                }

                _ = Trace.Listeners.Add(added);
            },
            restore: () =>
            {
                Trace.Listeners.Remove(added);
                foreach (TraceListener listener in removed)
                {
                    if (!Trace.Listeners.Contains(listener))
                    {
                        _ = Trace.Listeners.Add(listener);
                    }
                }
            });
    }
}

internal static class ImageClassListRestore
{
    private static readonly object s_registry = new();

    public static IDisposable Replace(List<LibraryImageClass>? replacement)
    {
        List<LibraryImageClass>? removed = ImageLibraries.LibraryImageClasses;
        return OrderedRestore.Push(
            s_registry,
            install: () => ImageLibraries.LibraryImageClasses = replacement!,
            restore: () =>
            {
                if (ReferenceEquals(ImageLibraries.LibraryImageClasses, replacement))
                {
                    ImageLibraries.LibraryImageClasses = removed!;
                }
            });
    }
}
