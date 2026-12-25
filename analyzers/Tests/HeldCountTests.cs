using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Aow.Analyzers.Tests;

public sealed class HeldCountTests
{
    private const string Header = """
        using System;

        public class HeldLock : IDisposable
        {
            public void Dispose() { }
            public void KeepRaised() { }
        }

        public class Gate
        {
            private HeldLock? _held;
            private int _count;
            private byte _narrowCount;
            private int _position;

            public void Lock() => _count += 1;
            public void Unlock() => _count -= 1;
            public void SynchronizeBegin() => _count++;
            public void SynchronizeEnd() => _count--;
            public void LockEvent() => _narrowCount = (byte)(_narrowCount + 1);
            public void UnlockEvent() => _narrowCount = (byte)(_narrowCount - 1);
            public IDisposable BeginUpdate() => throw new NotSupportedException();
            public void EndUpdate() { }
            public void Lock(int area) { }
            public void Unlock(int area) { }
            public HeldLock LockMap() => throw new NotSupportedException();
            public void LockArea() { }
            public void UnlockArea() { }
            public void Take(HeldLock held) { }
            public void Work() { }

        """;

    [Theory]
    [InlineData("_count += 1; Work(); _count -= 1;")]
    [InlineData("_count++; Work(); --_count;")]
    [InlineData("_narrowCount = (byte)(_narrowCount + 1); Work(); _narrowCount = (byte)(_narrowCount - 1);")]
    [InlineData("Lock(); Work(); Unlock();")]
    [InlineData("SynchronizeBegin(); Work(); SynchronizeEnd();")]
    [InlineData("LockEvent(); Work(); UnlockEvent();")]
    [InlineData("_ = BeginUpdate(); Work(); EndUpdate();")]
    [InlineData("Lock(); try { Work(); } catch { Unlock(); throw; }")]
    [InlineData("if (_position == 0) { Lock(); } Work(); if (_position == 0) { Unlock(); }")]
    [InlineData("Action run = () => { Lock(); Work(); Unlock(); };")]
    [InlineData("Run(); void Run() { Lock(); Work(); Unlock(); }")]
    // The try around a lambda ends before the lambda runs, so it covers no call in it.
    [InlineData("try { Action run = () => { Lock(); Work(); Unlock(); }; } finally { Work(); }")]
    [InlineData("try { Action run = () => { Lock(); Work(); Unlock(); }; } finally { Unlock(); }")]
    [InlineData("try { Work(); } catch { Action run = () => { try { Lock(); Work(); Unlock(); } catch { Work(); } }; }")]
    // The step before the try leaves the count raised.
    [InlineData("Lock(); Work(); try { Work(); } finally { Unlock(); }")]
    [InlineData("Lock(); object step = new(); try { Work(); } finally { Unlock(); }")]
    [InlineData("if (_position == 0) { Lock(); Work(); } try { Work(); } finally { Unlock(); }")]
    // Each raise has its own lower.
    [InlineData("Lock(); Work(); Unlock(); Lock(); try { Work(); } finally { Unlock(); }")]
    [InlineData("Lock(); try { Work(); } finally { Unlock(); } Lock(); Work(); Unlock();")]
    // The finally block of another count does not help, and a call in it can throw too.
    [InlineData("Lock(); try { Work(); } finally { UnlockArea(); } Unlock();")]
    [InlineData("Lock(); try { } finally { Work(); } Unlock();")]
    [InlineData("while (_position == 0) { Lock(); Work(); Unlock(); }")]
    // One way out keeps the count, and the other one lowers it after a call.
    [InlineData("Lock(); if (_position == 0) { return; } Work(); Unlock();")]
    // The Dispose of a holder is a lower.
    [InlineData("IDisposable held = BeginUpdate(); Work(); held.Dispose();")]
    [InlineData("HeldLock? held = _position == 0 ? LockMap() : null; Work(); held?.Dispose();")]
    [InlineData("HeldLock held; held = LockMap(); Work(); held.Dispose();")]
    public async Task ACountThatAThrowLeavesRaisedIsReported(string body)
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync(body));
        Assert.Equal(HeldCountAnalyzer.DiagnosticId, diagnostic.Id);
        Assert.Contains("lowers in the same method", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("_ = BeginUpdate(); Work();")]
    [InlineData("LockMap(); Work();")]
    [InlineData("_ = LockMap();")]
    [InlineData("HeldLock held = LockMap(); Work();")]
    [InlineData("HeldLock? held = LockMap(); if (held is not null) { Work(); }")]
    [InlineData("_ = new HeldLock();")]
    [InlineData("Action run = () => LockMap();")]
    // The lower of the lambda is no lower of the method.
    [InlineData("_ = BeginUpdate(); Action run = () => EndUpdate();")]
    public async Task AHolderThatNothingKeepsIsReported(string body)
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync(body));
        Assert.Equal(HeldCountAnalyzer.DiagnosticId, diagnostic.Id);
        Assert.Contains("nothing keeps it", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("_count += 1; try { Work(); } finally { _count -= 1; }")]
    [InlineData("Lock(); try { Work(); } finally { Unlock(); }")]
    [InlineData("using (BeginUpdate()) { Work(); }")]
    // Another method gives the count back.
    [InlineData("Lock(); Work();")]
    // The count goes down first, so nothing between the two holds it.
    [InlineData("Unlock(); Work(); Lock();")]
    // A count of the method alone ends with the method.
    [InlineData("int depth = 0; depth += 1; Work(); depth -= 1;")]
    // One run takes one of the two branches.
    [InlineData("if (_position == 0) { _count += 1; } else { Work(); _count -= 1; }")]
    [InlineData("switch (_position) { case 0: _count += 1; break; default: _count -= 1; break; }")]
    // A position is no count.
    [InlineData("_position++; Work(); _position--;")]
    // A lock with arguments, such as the lock of a surface, is no count.
    [InlineData("Lock(1); Work(); Unlock(1);")]
    // The lambda runs later, as the release of a holder does.
    [InlineData("Lock(); Action release = () => Unlock();")]
    // The way that raises the count leaves before the lower.
    [InlineData("if (_position == 0) { Lock(); return; } Work(); Unlock();")]
    [InlineData("while (_position == 0) { if (_count == 0) { Lock(); break; } Work(); } Work();")]
    // Nothing between the raise and the try can throw.
    [InlineData("Lock(); bool isDone = false; try { Work(); isDone = true; } finally { if (isDone) { Unlock(); } }")]
    [InlineData("Lock(); LockArea(); try { Work(); } finally { UnlockArea(); Unlock(); }")]
    [InlineData("if (_position == 0) { Lock(); } try { Work(); } finally { if (_position == 0) { Unlock(); } }")]
    [InlineData("try { Lock(); Work(); } finally { Unlock(); }")]
    [InlineData("Lock(); try { try { Work(); } catch { Work(); } } finally { Unlock(); }")]
    [InlineData("Lock(); Unlock();")]
    [InlineData("try { Action run = () => { Lock(); try { Work(); } finally { Unlock(); } }; } finally { Work(); }")]
    [InlineData("_ = BeginUpdate(); try { Work(); } finally { EndUpdate(); }")]
    // A loop that reads a text goes up at one word and down at another one.
    [InlineData("while (true) { switch (_position) { case 0: _count += 1; break; default: _count -= 1; break; } Work(); }")]
    // The holder has an owner.
    [InlineData("using HeldLock held = LockMap(); Work();")]
    [InlineData("using HeldLock? held = _position == 0 ? LockMap() : null; Work();")]
    [InlineData("HeldLock held = LockMap(); using (held) { Work(); }")]
    [InlineData("HeldLock held = LockMap(); try { Work(); } finally { held.Dispose(); }")]
    [InlineData("HeldLock held = LockMap(); Action release = () => held.Dispose(); Work();")]
    [InlineData("_held = LockMap(); Work();")]
    [InlineData("Take(LockMap()); Work();")]
    [InlineData("LockMap().KeepRaised(); Work();")]
    [InlineData("Func<HeldLock> run = () => LockMap(); Work();")]
    public async Task ACountThatIsHeldOrNotPairedPasses(string body) => Assert.Empty(await CheckAsync(body));

    private static async Task<ImmutableArray<Diagnostic>> CheckAsync(string body)
        => await Harness.DiagnosticsAsync($"{Header}    public void Check() {{ {body} }}\n}}\n", analyzer: new HeldCountAnalyzer());
}
