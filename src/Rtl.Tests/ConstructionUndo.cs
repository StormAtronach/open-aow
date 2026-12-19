namespace Aow.Rtl.Tests;

// The unwind of a half-built fixture, as in the game tests.
internal static class ConstructionUndo
{
    // A half-built scope can throw while it releases objects. The original failure stays the result.
    internal static void Call(Action restore)
    {
        try
        {
            restore();
        }
        catch (Exception)
        {
        }
    }
}
