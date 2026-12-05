using System.Reflection;
using System.Runtime.CompilerServices;
using Aow.Rtl.Localize;
using Microsoft.Extensions.Logging;

namespace Aow.Rtl.Tests;

/// <summary>
/// Issue 417: the tables that replaced the weak tables keep their lifetime. A value that refers to
/// its key does not keep the key alive, a value lives while its key lives, and a first add from
/// several threads makes one value.
/// </summary>
public sealed class EphemeronListTests
{
    private sealed class Key;

    private sealed class Value(Key key)
    {
        public Key Key { get; } = key;
    }

    [Fact]
    public void AValueThatRefersToItsKeyDoesNotKeepTheKeyAlive()
    {
        EphemeronList<Key, Value> table = new();
        WeakReference key = AddEntry(table);

        Collect();

        Assert.False(key.IsAlive);
        Assert.Equal(0, table.Count);
    }

    [Fact]
    public void AValueLivesWhileItsKeyLives()
    {
        EphemeronList<Key, Value> table = new();
        Key key = new();
        WeakReference value = AddValue(table, key: key);

        Collect();

        Assert.True(value.IsAlive);
        Assert.Same(value.Target, table.Find(key));
        GC.KeepAlive(key);
    }

    [Fact]
    public void FirstAddsFromManyThreadsMakeOneValue()
    {
        EphemeronList<Key, Value> table = new();
        Key key = new();
        const int threadCount = 8;
        using Barrier barrier = new(threadCount);
        Value[] values = new Value[threadCount];
        Thread[] threads = new Thread[threadCount];
        for (int i = 0; i < threadCount; i++)
        {
            int index = i;
            threads[i] = new Thread(() =>
            {
                barrier.SignalAndWait();
                values[index] = table.GetOrAdd(key, create: () => new Value(key));
            });
            threads[i].Start();
        }

        foreach (Thread thread in threads)
        {
            thread.Join();
        }

        Assert.All(values, value => Assert.Same(values[0], value));
        Assert.Equal(1, table.Count);
    }

    [Fact]
    public void AFactoryThatAddsTheSameKeyLeavesOneValue()
    {
        EphemeronList<Key, Value> table = new();
        Key key = new();
        Value? inner = null;
        Value result = table.GetOrAdd(key, create: () =>
        {
            inner = table.GetOrAdd(key, create: () => new Value(key));
            return new Value(key);
        });

        Assert.Same(inner, result);
        Assert.Same(result, table.Find(key));
        Assert.Equal(1, table.Count);
    }

    [Fact]
    public void ALoggerThatRefersToItsFactoryDoesNotKeepTheFactoryAlive()
    {
        WeakReference factory = LogThroughFactory();

        Collect();

        Assert.False(factory.IsAlive);
    }

    [Fact]
    public void TheNativeValuesOfACollectedComponentGo()
    {
        IvCustomTranslator translator = new();
        WeakReference component = AddNativeValues(translator);

        Collect();

        Assert.False(component.IsAlive);
        object table = typeof(IvCustomTranslator).GetField("_nativeValues", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(translator)!;
        Assert.Equal(0, (int)table.GetType().GetProperty("Count")!.GetValue(table)!);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference AddEntry(EphemeronList<Key, Value> table)
    {
        Key key = new();
        _ = table.GetOrAdd(key, create: () => new Value(key));
        Assert.Equal(1, table.Count);
        return new WeakReference(key);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference AddValue(EphemeronList<Key, Value> table, Key key) => new(table.GetOrAdd(key, create: () => new Value(key)));

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference LogThroughFactory()
    {
        SelfReferencingLoggerFactory factory = new();
        using (RtlHost.IsolateLoggerFactory(factory))
        {
            Assert.Same(factory, ((SelfReferencingLoggerFactory.Logger)RtlHost.LoggerFor("Ephemeron")).Factory);
        }

        return new WeakReference(factory);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference AddNativeValues(IvCustomTranslator translator)
    {
        Component component = new();
        MethodInfo nativeValues = typeof(IvCustomTranslator).GetMethod("NativeValues", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)!;
        _ = nativeValues.Invoke(translator, parameters: [component]);
        return new WeakReference(component);
    }

    private static void Collect()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    // Each logger refers to its factory, as a real factory's loggers do.
    private sealed class SelfReferencingLoggerFactory : ILoggerFactory
    {
        public ILogger CreateLogger(string categoryName) => new Logger(this);

        public void AddProvider(ILoggerProvider provider) { }

        public void Dispose() { }

        public sealed class Logger(SelfReferencingLoggerFactory factory) : ILogger
        {
            public SelfReferencingLoggerFactory Factory { get; } = factory;

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => false;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) { }
        }
    }
}
