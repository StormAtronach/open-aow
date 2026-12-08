using System.Runtime.InteropServices;
using Aow.Platform;
using Microsoft.Extensions.Logging;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 489. The 555 expansion and the pitched row copy, with no video driver. One-pixel rows
/// take the scalar tail. The full row takes the vector path when the runtime has one.
/// </summary>
public sealed class Rgb555ExpansionTests
{
    [Fact]
    public void EveryRgb555ColorMatchesBitReplication()
    {
        Assert.Equal(0x0000_0039u, Expanded(0x0007));
        Assert.Equal(0x0000_00FFu, Expanded(0x001F));
        Assert.Equal(0x0000_FF00u, Expanded(0x03E0));
        Assert.Equal(0x00FF_0000u, Expanded(0x7C00));
        Assert.Equal(0x00FF_FFFFu, Expanded(0x7FFF));

        ushort[] source = new ushort[32_768];
        uint[] expanded = new uint[source.Length];
        ushort[] onePixel = new ushort[1];
        uint[] oneExpanded = new uint[1];
        for (int color = 0; color < source.Length; color++)
        {
            source[color] = (ushort)color;
            onePixel[0] = (ushort)color;
            Rgb555Expansion.ExpandRow(onePixel, destination: oneExpanded);
            Assert.Equal(Expanded(onePixel[0]), oneExpanded[0]);
        }

        Rgb555Expansion.ExpandRow(source, destination: expanded);
        for (int color = 0; color < source.Length; color++)
        {
            Assert.Equal(Expanded(source[color]), expanded[color]);
        }
    }

    [Fact]
    public unsafe void ExpandFrameLeavesBytesPastAWiderPitch()
    {
        const int width = 3;
        const int height = 2;
        const int sourcePitch = 8;
        const int destinationPitch = 16;
        ushort[] row0 = [0x0007, 0x03E0, 0x7C00];
        ushort[] row1 = [0x7FFF, 0x0001, 0x0010];
        byte[] source = new byte[sourcePitch * height];
        source.AsSpan().Fill(0xA5);
        WriteRow(source.AsSpan(0, length: sourcePitch), pixels: row0);
        WriteRow(source.AsSpan(sourcePitch, length: sourcePitch), pixels: row1);
        byte[] destination = new byte[destinationPitch * height];
        destination.AsSpan().Fill(0x5A);
        fixed (byte* destinationPixels = destination)
        {
            Rgb555Expansion.ExpandFrame(
                source: source,
                sourceIndex: 0,
                sourcePitch: sourcePitch,
                width: width,
                height: height,
                destinationPixels: destinationPixels,
                destinationPitch: destinationPitch);
        }

        AssertRow(destination, rowStart: 0, destinationPitch: destinationPitch, pixels: row0);
        AssertRow(destination, rowStart: destinationPitch, destinationPitch: destinationPitch, pixels: row1);
    }

    [Fact]
    public unsafe void ExpandFrameReadsANegativeSourcePitchFromTheFirstRow()
    {
        const int width = 2;
        const int height = 2;
        const int sourcePitch = -8;
        const int destinationPitch = 12;
        ushort[] row0 = [0x001F, 0x03E0];
        ushort[] row1 = [0x7C00, 0x0007];
        byte[] source = new byte[16];
        source.AsSpan().Fill(0xA5);
        WriteRow(source.AsSpan(8, length: 8), pixels: row0);
        WriteRow(source.AsSpan(0, length: 8), pixels: row1);
        byte[] destination = new byte[destinationPitch * height];
        destination.AsSpan().Fill(0x5A);
        fixed (byte* destinationPixels = destination)
        {
            Rgb555Expansion.ExpandFrame(
                source: source,
                sourceIndex: 8,
                sourcePitch: sourcePitch,
                width: width,
                height: height,
                destinationPixels: destinationPixels,
                destinationPitch: destinationPitch);
        }

        AssertRow(destination, rowStart: 0, destinationPitch: destinationPitch, pixels: row0);
        AssertRow(destination, rowStart: destinationPitch, destinationPitch: destinationPitch, pixels: row1);
    }

    [Fact]
    public void RejectsALockedPitchThatCannotHoldTheRowAndLogsOnce()
    {
        SdlDisplayHost.ResetReportedLockedPitchForTests();
        try
        {
            using CollectingLoggerFactory logs = new();
            using (RtlHost.IsolateLoggerFactory(logs))
            {
                Assert.True(SdlDisplayHost.RejectLockedPitch(texturePitch: 0, width: 1));
                Assert.True(SdlDisplayHost.RejectLockedPitch(texturePitch: 7, width: 2));
                Assert.True(SdlDisplayHost.RejectLockedPitch(texturePitch: 6, width: 1));
                Assert.True(SdlDisplayHost.RejectLockedPitch(texturePitch: -4, width: 1));
                Assert.False(SdlDisplayHost.RejectLockedPitch(texturePitch: 4, width: 1));
                Assert.False(SdlDisplayHost.RejectLockedPitch(texturePitch: 8, width: 1));
                Assert.False(SdlDisplayHost.RejectLockedPitch(texturePitch: 12, width: 2));
            }

            LoggedLine line = Assert.Single(logs.Entries);
            Assert.Equal(LogLevel.Warning, line.Level);
            Assert.Contains("pitch 0", line.Text);
            Assert.Contains("the frame is skipped", line.Text);
        }
        finally
        {
            SdlDisplayHost.ResetReportedLockedPitchForTests();
        }
    }

    private static void WriteRow(Span<byte> row, ReadOnlySpan<ushort> pixels)
    {
        Span<ushort> storedPixels = MemoryMarshal.Cast<byte, ushort>(row);
        pixels.CopyTo(storedPixels);
    }

    private static void AssertRow(byte[] destination, int rowStart, int destinationPitch, ReadOnlySpan<ushort> pixels)
    {
        int rowBytes = pixels.Length * 4;
        Span<uint> written = MemoryMarshal.Cast<byte, uint>(destination.AsSpan(rowStart, length: rowBytes));
        for (int i = 0; i < pixels.Length; i++)
        {
            Assert.Equal(Expanded(pixels[i]), written[i]);
        }

        ReadOnlySpan<byte> padding = destination.AsSpan(rowStart + rowBytes, length: destinationPitch - rowBytes);
        for (int i = 0; i < padding.Length; i++)
        {
            Assert.Equal((byte)0x5A, padding[i]);
        }
    }

    /// <summary>Places each 5-bit channel in the high bits of its byte and repeats the top three bits below them.</summary>
    private static uint Expanded(ushort pixel)
    {
        uint blue = Replicated((uint)(pixel & 0b1_1111));
        uint green = Replicated((uint)((pixel >> 5) & 0b1_1111));
        uint red = Replicated((uint)((pixel >> 10) & 0b1_1111));
        return (red << 16) | (green << 8) | blue;
    }

    private static uint Replicated(uint channel)
    {
        uint bit4 = (channel >> 4) & 1;
        uint bit3 = (channel >> 3) & 1;
        uint bit2 = (channel >> 2) & 1;
        uint bit1 = (channel >> 1) & 1;
        uint bit0 = channel & 1;
        return (bit4 << 7) | (bit3 << 6) | (bit2 << 5) | (bit1 << 4) | (bit0 << 3) | (bit4 << 2) | (bit3 << 1) | bit2;
    }

    private readonly record struct LoggedLine(LogLevel Level, string Text);

    private sealed class CollectingLoggerFactory : ILoggerFactory
    {
        private readonly List<LoggedLine> _entries = [];

        public IReadOnlyList<LoggedLine> Entries => _entries;

        public ILogger CreateLogger(string categoryName) => new Collector(_entries);

        public void AddProvider(ILoggerProvider provider)
        {
        }

        public void Dispose()
        {
        }

        private sealed class Collector(List<LoggedLine> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
                => entries.Add(new LoggedLine(Level: logLevel, Text: formatter(state, exception)));
        }
    }
}
