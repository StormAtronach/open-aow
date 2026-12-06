using System.Globalization;

namespace Aow.Game.Draw;

/// <summary>Experiment switches for smooth map panning. The process reads them once from the
/// environment. With no variable set the game runs as before.</summary>
public static class PanExperiment
{
    /// <summary>AOW_PAN_SPLIT=1: game logic keeps its 33 ms tick, the screen redraws every frame
    /// of the split loop and the edge scroll moves by elapsed time.</summary>
    public static bool Split { get; } = Read("AOW_PAN_SPLIT") == "1";

    /// <summary>AOW_PAN_CACHE=N: the static map is cached with a margin of N game pixels.</summary>
    public static int CacheMargin { get; } = ReadInt("AOW_PAN_CACHE", fallback: 0);

    /// <summary>AOW_PAN_VERIFY=1: every cached frame is compared with the original static drawing.</summary>
    public static bool Verify { get; } = Read("AOW_PAN_VERIFY") == "1";

    /// <summary>AOW_PAN_VSYNC=N: the renderer's vsync interval. -1 keeps the default.</summary>
    public static int VSyncInterval { get; } = ReadInt("AOW_PAN_VSYNC", fallback: -1);

    /// <summary>AOW_PAN_HZ=N: the split loop paces itself with the timer at N frames per second.
    /// 0 leaves the pacing to vsync.</summary>
    public static double TimerRate { get; } = ReadInt("AOW_PAN_HZ", fallback: 0);

    /// <summary>AOW_PAN_SPEED=N: edge scroll speed in game pixels per 33 ms tick (16 in the original).</summary>
    public static int ScrollStep { get; } = ReadInt("AOW_PAN_SPEED", fallback: 16);

    /// <summary>AOW_PAN_GRAIN=N: the split loop moves the view in whole multiples of N game pixels.
    /// The fog and the shadows are a one-pixel checkerboard fixed to the map. An odd step flips
    /// that checkerboard on screen, so the default of 2 keeps it still while the view moves.</summary>
    public static int ScrollGrain { get; } = Math.Max(1, ReadInt("AOW_PAN_GRAIN", fallback: 2));

    /// <summary>AOW_PAN_LAYER=N: the map is composed once per logic tick into a layer larger than
    /// the view by N game pixels, and frames between ticks only blit the layer.</summary>
    public static int LayerMargin { get; } = ReadInt("AOW_PAN_LAYER", fallback: 0);

    public static long RandomDraws { get; set; }
    public static long SeedSets { get; set; }
    public static int MapDraws { get; set; }
    public static int LayerMisses { get; set; }

    public static bool LogicTick { get; set; } = true;
    public static int SceneX { get; set; }
    public static int SceneY { get; set; }
    public static int StaticRedraws { get; set; }
    public static int CacheRedraws { get; set; }
    public static long VerifyEdgePixels { get; set; }
    public static long VerifyInnerPixels { get; set; }
    public static double ShowSceneMilliseconds { get; set; }

    private static readonly StreamWriter? s_log = OpenLog();

    private static string? Read(string name) => Environment.GetEnvironmentVariable(name);

    private static int ReadInt(string name, int fallback)
        => int.TryParse(Read(name), style: NumberStyles.Integer, provider: CultureInfo.InvariantCulture, result: out int value) ? value : fallback;

    private static StreamWriter? OpenLog()
    {
        string? path = Read("AOW_PAN_LOG");
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        StreamWriter writer = new(path) { NewLine = "\n" };
        writer.WriteLine($"# split={Split} cache={CacheMargin} verify={Verify} vsync={VSyncInterval} hz={TimerRate} step={ScrollStep} grain={ScrollGrain}");
        writer.WriteLine("start_ms,drawn_ms,presented_ms,tick,scene_x,scene_y,static_redraws,cache_redraws,show_scene_ms,verify_edge,verify_inner,random_draws,seed_sets,map_draws,layer_misses");
        Aow.Rtl.DelphiRandom.RandomTrace = entry =>
        {
            if (entry.Kind == "seed")
            {
                SeedSets++;
            }
            else
            {
                RandomDraws++;
            }
        };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => writer.Flush();
        return writer;
    }

    /// <summary>Writes one line per presented frame and resets the frame's counters.</summary>
    public static void LogFrame(double start, double drawn, double presented, bool tick)
    {
        if (s_log is not null)
        {
            s_log.WriteLine(string.Create(provider: CultureInfo.InvariantCulture, handler:
                $"{start:F3},{drawn:F3},{presented:F3},{(tick ? 1 : 0)},{SceneX},{SceneY},{StaticRedraws},{CacheRedraws},{ShowSceneMilliseconds:F3},{VerifyEdgePixels},{VerifyInnerPixels},{RandomDraws},{SeedSets},{MapDraws},{LayerMisses}"));
            if (++s_lines % 256 == 0)
            {
                s_log.Flush();
            }
        }

        RandomDraws = 0;
        SeedSets = 0;
        MapDraws = 0;
        LayerMisses = 0;
        StaticRedraws = 0;
        CacheRedraws = 0;
        VerifyEdgePixels = 0;
        VerifyInnerPixels = 0;
        ShowSceneMilliseconds = 0;
    }

    private static long s_lines;

    /// <summary>Writes a free text line to the log, for the renderer state.</summary>
    public static void Note(string text)
    {
        if (s_log is not null)
        {
            s_log.WriteLine("# " + text);
            s_log.Flush();
        }
    }
}
