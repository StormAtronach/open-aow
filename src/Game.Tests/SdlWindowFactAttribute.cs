namespace Aow.Game.Tests;

/// <summary>
/// Skips an SDL window test when the machine has no display. The reason names the missing display.
/// A display that fails to initialize still runs the test, and that failure stays a failure.
/// </summary>
public class SdlWindowFactAttribute : FactAttribute
{
    public SdlWindowFactAttribute()
    {
        if (DisplayProbe.MissingDisplayReason is string reason)
        {
            Skip = reason;
        }
    }
}

/// <summary>
/// An installed-game window test. A missing display skips it with the display reason. With a
/// display, a missing game install skips it with the install reason.
/// </summary>
public sealed class InstalledSdlWindowFactAttribute : SdlWindowFactAttribute
{
    public InstalledSdlWindowFactAttribute()
    {
        if (Skip is null && InstalledSave.SkipReason is string reason)
        {
            Skip = reason;
        }
    }
}

/// <summary>
/// An installed-game window theory. A missing display skips every row with the display reason.
/// With a display, a missing game install skips every row with the install reason.
/// </summary>
public sealed class InstalledSdlWindowTheoryAttribute : TheoryAttribute
{
    public InstalledSdlWindowTheoryAttribute()
    {
        if (DisplayProbe.MissingDisplayReason is string reason)
        {
            Skip = reason;
        }
        else if (InstalledSave.SkipReason is string installed)
        {
            Skip = installed;
        }
    }
}
