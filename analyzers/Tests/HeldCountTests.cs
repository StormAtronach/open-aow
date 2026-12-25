using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Aow.Analyzers.Tests;

public sealed class HeldCountTests
{
    private const string Header = """
        using System;

        public class Gate
        {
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
    public async Task ACountThatAThrowLeavesRaisedIsReported(string body)
    {
        Diagnostic diagnostic = Assert.Single(await CheckAsync(body));
        Assert.Equal(HeldCountAnalyzer.DiagnosticId, diagnostic.Id);
        Assert.Contains("HeldLock", diagnostic.GetMessage(), comparisonType: StringComparison.Ordinal);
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
    public async Task ACountThatIsHeldOrNotPairedPasses(string body) => Assert.Empty(await CheckAsync(body));

    private static async Task<ImmutableArray<Diagnostic>> CheckAsync(string body)
        => await Harness.DiagnosticsAsync($"{Header}    public void Check() {{ {body} }}\n}}\n", analyzer: new HeldCountAnalyzer());
}
