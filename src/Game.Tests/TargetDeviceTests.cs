using Aow.Platform;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 663. --min-size sets the smallest game image of the window, and --target-device sets the
/// display defaults of a device. A switch of its own wins over the device.
/// </summary>
public sealed class TargetDeviceTests
{
    [Fact]
    public void WithoutTheSwitchesTheDefaultsStay()
    {
        DisplaySizeRequest request = DisplaySizeRequest.Read(["--windowed", "--scale", "2"]);
        Assert.Equal(new DisplaySizeRequest(MinimumWidth: 640, MinimumHeight: 480, Device: null, Error: null), request);
        Assert.Equal(1, request.Scale(requested: null));
        Assert.Null(request.Fullscreen(requested: null));
    }

    [Theory]
    [InlineData("iphone-15-pro", 734, 372, 3, false)]
    [InlineData("ipad-mini-6", 1_133, 744, 2, false)]
    [InlineData("pixel-3", 720, 360, 3, false)]
    public void ADeviceSetsItsDefaults(string name, int minimumWidth, int minimumHeight, int scale, bool fullscreen)
    {
        DisplaySizeRequest request = DisplaySizeRequest.Read(["--target-device", name]);
        Assert.Null(request.Error);
        Assert.Equal((minimumWidth, minimumHeight), (request.MinimumWidth, request.MinimumHeight));
        Assert.Equal(scale, request.Scale(requested: null));
        Assert.Equal(fullscreen, actual: request.Fullscreen(requested: null));
    }

    // The theory above names every device, so a new one brings its own row.
    [Fact]
    public void TheDeviceTableHasUniqueUsableRows()
    {
        Assert.Equal(["iphone-15-pro", "ipad-mini-6", "pixel-3"], TargetDevice.All.Select(static device => device.Name));
        Assert.All(TargetDevice.All, action: static device => Assert.True(device is { MinimumWidth: >= 320, MinimumHeight: >= 200, Scale: > 0 }));
    }

    [Theory]
    [InlineData("--target-device", "iphone-15-pro", "--min-size", "800x400")]
    [InlineData("--min-size", "800x400", "--target-device", "iphone-15-pro")]
    public void AnExplicitMinimumSizeWinsOverTheDevice(params string[] arguments)
    {
        DisplaySizeRequest request = DisplaySizeRequest.Read(arguments);
        Assert.Equal((800, 400), (request.MinimumWidth, request.MinimumHeight));
        Assert.Equal(3, request.Scale(requested: null));
        Assert.False(request.Fullscreen(requested: null));
    }

    [Fact]
    public void AnExplicitScaleAndModeWinOverTheDevice()
    {
        DisplaySizeRequest request = DisplaySizeRequest.Read(["--target-device", "iphone-15-pro"]);
        Assert.Equal(1, request.Scale(requested: "1"));
        Assert.True(request.Fullscreen(DisplayModeRequest.Read(["--fullscreen"]).Fullscreen));
        Assert.False(request.Fullscreen(DisplayModeRequest.Read(["--windowed"]).Fullscreen));
        Assert.Equal((734, 372), (request.MinimumWidth, request.MinimumHeight));
    }

    [Theory]
    [InlineData("--target-device", "iphone-1")]
    [InlineData("--target-device", "iPhone-15-Pro")]
    [InlineData("--target-device")]
    public void AnUnknownDeviceNamesTheKnownOnes(params string[] arguments)
        => Assert.Contains("Known devices: iphone-15-pro, ipad-mini-6, pixel-3.", DisplaySizeRequest.Read(arguments).Error, comparisonType: StringComparison.Ordinal);

    [Theory]
    [InlineData("734")]
    [InlineData("734x")]
    [InlineData("x372")]
    [InlineData("734x372x1")]
    [InlineData("734,372")]
    [InlineData("0x372")]
    [InlineData("734x-372")]
    [InlineData("734 x 372")]
    [InlineData("99999999999x372")]
    [InlineData("--mute")]
    [InlineData(null)]
    public void AMalformedSizeIsRefused(string? size)
    {
        string[] arguments = size is null ? ["--min-size"] : ["--min-size", size];
        Assert.Contains("--min-size", DisplaySizeRequest.Read(arguments).Error, comparisonType: StringComparison.Ordinal);
        Assert.NotNull(DisplaySizeRequest.Read(["--target-device", "iphone-15-pro", .. arguments]).Error);
    }

    [Theory]
    [InlineData("319x200", false)]
    [InlineData("320x199", false)]
    [InlineData("320x200", true)]
    [InlineData("16384x16384", true)]
    [InlineData("16385x480", false)]
    [InlineData("640x16385", false)]
    [InlineData("100000x100000", false)]
    public void AMinimumSizeHasBounds(string size, bool isTaken)
    {
        string? error = DisplaySizeRequest.Read(["--min-size", size]).Error;
        if (isTaken)
        {
            Assert.Null(error);
        }
        else
        {
            Assert.Contains("It takes 320x200 to 16384x16384.", error, comparisonType: StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("--target-device", "iphone-1", "Known devices: iphone-15-pro, ipad-mini-6, pixel-3.")]
    [InlineData("--min-size", "734", "--min-size 734 is not a size.")]
    public async Task ABadSwitchEndsTheProcessWithTheReason(string name, string value, string reason)
    {
        (int code, string output, string error) = await WindowedFlagTests.Launch(name, value);
        Assert.Equal(1, code);
        Assert.Contains(reason, error, comparisonType: StringComparison.Ordinal);
        Assert.Contains("[--target-device NAME]", error, comparisonType: StringComparison.Ordinal);
        Assert.DoesNotContain("Title scene", output + error, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task HelpListsTheSwitchesAndTheDevices()
    {
        (int code, string output, _) = await WindowedFlagTests.Launch("--help");
        Assert.Equal(0, code);
        Assert.Contains("[--min-size WIDTHxHEIGHT] [--target-device NAME]", output, comparisonType: StringComparison.Ordinal);
        Assert.Contains("iphone-15-pro: --min-size 734x372 --scale 3 --windowed", output, comparisonType: StringComparison.Ordinal);
        Assert.Contains("ipad-mini-6: --min-size 1133x744 --scale 2 --windowed", output, comparisonType: StringComparison.Ordinal);
        Assert.Contains("pixel-3: --min-size 720x360 --scale 3 --windowed", output, comparisonType: StringComparison.Ordinal);
    }
}
