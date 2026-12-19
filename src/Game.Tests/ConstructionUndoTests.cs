namespace Aow.Game.Tests;

// A constructor writes a process-wide value and then throws. Dispose never runs, so the write
// stays until the constructor records an undo at the write.
public sealed class ConstructionUndoTests
{
    private static int s_marker;

    private sealed class WritesThenThrows : IDisposable
    {
        private readonly ConstructionUndo _undo = new();

        internal WritesThenThrows()
        {
            try
            {
                s_marker = 1;
                _undo.Keep(() => s_marker = 0);
                throw new InvalidOperationException("The constructor continues after the write.");
            }
            catch
            {
                _undo.Dispose();
                throw;
            }
        }

        public void Dispose() => _undo.Dispose();
    }

    [Fact]
    public void AThrowAfterAWriteUndoesTheWrite()
    {
        int before = s_marker;
        try
        {
            _ = Assert.Throws<InvalidOperationException>(() => new WritesThenThrows());
            Assert.Equal(before, s_marker);
        }
        finally
        {
            s_marker = before;
        }
    }
}
