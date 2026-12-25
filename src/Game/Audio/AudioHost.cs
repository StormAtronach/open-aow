using System.Diagnostics.CodeAnalysis;
using static Aow.Rtl.DelphiPaths;
using static Aow.Rtl.LegacyApplication;

namespace Aow.Game.Audio;

public static class AudioHost
{
    internal static string BaseSoundEnginePath { get; set; } = "";

    // Initialize makes it and Finalize drops it.
    [AllowNull]
    public static SongPlayer SongPlayer { get => field!; set; }

    public static SongPlayer? SongPlayerOrNull => SongPlayer;

    public static SoundSystem? SoundSystem { get; set; } = default;

    // Initialize or the first registration makes it.
    [AllowNull]
    internal static SoundSystemList SoundSystems { get => field!; set; }

    internal static SoundSystemList? SoundSystemsOrNull => SoundSystems;

    // Initialize makes it and Finalize drops it.
    [AllowNull]
    internal static SampleDataList SampleDataList { get => field!; set; }

    internal static SampleDataList? SampleDataListOrNull => SampleDataList;

    // Initialize makes it and Finalize drops it.
    [AllowNull]
    internal static SampleList SampleList { get => field!; set; }

    internal static SampleList? SampleListOrNull => SampleList;

    internal static void Initialize()
    {
        BaseSoundEnginePath = ExtractFilePath(Application.ExeName);

        SampleList = [];
        SampleDataList = [];
        SoundSystems ??= [];

        SongPlayer = new SongPlayer();
    }

    internal static void Finalize()
    {
        SongPlayer = null;
        TeardownSequence teardown = new();
        teardown.Step("samples", step: static () => SampleListOrNull?.Dispose());
        SampleList = null;
        teardown.Step("sample data", step: static () =>
        {
            if (SampleDataList.Count != 0)
            {
                ShowMessage("Inproper use of Sound Engine (SoundData still loaded)!");
            }
        });
        SampleDataList = null;
        teardown.Step("sound system", step: static () => SoundSystem?.Dispose());
        SoundSystem = null;
        teardown.Step("sound systems", step: static () => SoundSystemsOrNull?.Dispose());
        teardown.Finish();
    }
}
