using Aow.Rtl;
using static Aow.Rtl.DelphiPaths;
using static Aow.Rtl.DelphiStreams;
using static Aow.Rtl.DelphiStrings;
using static Aow.Rtl.DelphiTextCompare;
using static Aow.Rtl.PCharStrings;

namespace Aow.Game.Audio;

public static class AudioPlayback
{
    public static void LockSampleData(string name)
    {
        if (AudioHost.SoundSystem is not null)
        {
            SampleData? sampleData = AudioHost.SampleDataList.Find(name);
            if (sampleData is null)
            {
                _ = AudioHost.SoundSystem.SampleDataClass().CreateInstance(name);
            }
            else
            {
                sampleData.AddRef();
            }
        }
    }

    public static void UnlockSampleData(string name)
    {
        SampleData? sampleData = AudioHost.SampleDataList.Find(name);
        sampleData?.Release();
    }

    public static int SamplesActive() => AudioHost.SampleList.Count;

    public static int SamplesLoaded() => AudioHost.SampleDataList.Count;

    public static bool InitializeSoundSystem(string name, in SoundSettings settings)
    {
        SoundSystemClass? soundSystemClass = IsEmpty(name) ? AudioHost.SoundSystems.Count != 0 ? AudioHost.SoundSystems[0] : null : AudioHost.SoundSystems.Find(name);

        if (soundSystemClass is not null)
        {
            if (AudioHost.SoundSystem is not null)
            {
                ReleaseSoundSystem();
            }

            SoundSystem soundSystem = soundSystemClass.CreateInstance();
            AudioHost.SoundSystem = soundSystem;
            bool isActive = false;
            try
            {
                isActive = soundSystem.Activate(settings);
            }
            finally
            {
                // A system that did not start is not there for the next sound (deviations.md section 275).
                if (!isActive)
                {
                    AudioHost.SoundSystem = null;
                    TeardownSequence.RunRelease("sound system", release: soundSystem.Dispose);
                }
            }

            return isActive;
        }

        return false;
    }

    public static void ReleaseSoundSystem()
    {
        if (AudioHost.SoundSystem is not null)
        {
            TeardownSequence teardown = new();
            teardown.Step("song", step: static () => _ = AudioHost.SongPlayerOrNull?.Stop(true));
            teardown.Step("samples", step: static () => AudioHost.SampleListOrNull?.Clear());
            teardown.Step("sound system", step: AudioHost.SoundSystem.Dispose);
            AudioHost.SoundSystem = null;
            teardown.Finish();
        }
    }

    internal static void FadeMusicVolume(int volume, int speed) => AudioHost.SoundSystem?.FadeMusicVolume(volume, speed);

    internal static void SetSfxVolume(int volume) => AudioHost.SoundSystem?.SetSfxVolume(volume);

    internal static bool SfxEnabled => AudioHost.SoundSystem is not null && AudioHost.SoundSystem.SfxEnabled;

    internal static SoundSettings SoundSettings => AudioHost.SoundSystem is not null ? AudioHost.SoundSystem.SoundSettings : default;

    internal static SongStatus? BackupSongStatus() => AudioHost.SoundSystem?.BackupSongStatus();

    internal static string GetSongName(string fileName)
    {
        Span<byte> title = stackalloc byte[28];
        Stream stream = OpenFile(AudioHost.BaseSoundEnginePath + fileName, mode: FileOpenMode.Read | FileOpenMode.ShareDenyWrite);
        string result;
        try
        {
            string extension = UpperCase(ExtractFileExt(fileName));
            title.Clear();
            if (extension == ".IT")
            {
                _ = stream.Seek(4, origin: SeekOrigin.Begin);
                _ = stream.Read(title);
                return StrPasBuffer(title);
            }
            else
            {
                if (extension == ".S3M")
                {
                    _ = stream.Read(title);
                    return StrPasBuffer(title);
                }
                else
                {
                    result = ExtractFileName(fileName);
                    int dotPosition = Pos(".", haystack: result);
                    if (dotPosition != 0)
                    {
                        return Copy(result, index: 1, count: dotPosition - 1);
                    }
                }
            }
        }
        finally
        {
            stream.Dispose();
        }

        return result;
    }

    public static void ProcessSound()
    {
        if (AudioHost.SampleListOrNull is not null)
        {
            for (int i = AudioHost.SampleList.Count - 1; i >= 0; i--)
            {
                // The list holds only live samples.
                AudioHost.SampleList.List[i]!.Update();
            }
        }

        AudioHost.SongPlayerOrNull?.Update();

        AudioHost.SoundSystem?.Process();
    }

    internal static void SetMusicVolume(int volume) => AudioHost.SoundSystem?.SetMusicVolume(volume);

    internal static int MusicVolume => AudioHost.SoundSystem is not null ? AudioHost.SoundSystem.MusicVolume : -1;

    internal static bool MusicEnabled => AudioHost.SoundSystem is not null && AudioHost.SoundSystem.MusicEnabled;

    internal static Sample? PlaySample(string name)
    {
        Sample result;
        if (AudioHost.SoundSystem is not null && AudioHost.SoundSystem.SfxEnabled)
        {
            try
            {
                SampleData? sampleData = AudioHost.SampleDataList.Find(name);
                if (sampleData is null)
                {
                    sampleData = AudioHost.SoundSystem.SampleDataClass().CreateInstance(name);
                    result = AudioHost.SoundSystem.SampleClass().CreateInstance(sampleData);
                    sampleData.Release();
                }
                else
                {
                    result = AudioHost.SoundSystem.SampleClass().CreateInstance(sampleData);
                }

                result.Execute();
            }
            catch
            {
                NoteUnreadableSample(name);
                return null;
            }
        }
        else
        {
            return null;
        }

        return result;
    }

    public static Sample? PlaySample(string name, int volume, bool looped, int delay, SamplePanning panning, Action<Sample, SampleCallbackMode>? callback)
    {
        Sample result;
        if (AudioHost.SoundSystem is not null && AudioHost.SoundSystem.SfxEnabled)
        {
            try
            {
                SampleData? sampleData = AudioHost.SampleDataList.Find(name);
                if (sampleData is null)
                {
                    sampleData = AudioHost.SoundSystem.SampleDataClass().CreateInstance(name);
                    result = AudioHost.SoundSystem.SampleClass().CreateInstance(sampleData);
                    sampleData.Release();
                }
                else
                {
                    result = AudioHost.SoundSystem.SampleClass().CreateInstance(sampleData);
                }

                result.Looped = looped;
                result.Delay = delay;
                result.Panning = panning;
                result.SetCallbackHandler(callback);
                result.Volume = volume;
                result.Execute();
            }
            catch
            {
                NoteUnreadableSample(name);
                return null;
            }
        }
        else
        {
            return null;
        }

        return result;
    }

    // A file that cannot be read is named once.
    private static HashSet<string>? s_unreadableSamples;

    private static void NoteUnreadableSample(string name)
    {
        if ((s_unreadableSamples ??= []).Add(name))
        {
            HostLog.Warning(RtlHost.Logger, text: $"Sound file {name} did not play.");
        }
    }

    internal static bool PlaySong(string fileName, int fadeOut, int fadeIn, bool loop) => AudioHost.SoundSystem is not null && AudioHost.SoundSystem.PlaySong(fileName, fadeOut, fadeIn, loop);

    public static SampleData? CreateSampleData(ReadOnlySpan<WaveFormat> format, object data, int size) => AudioHost.SoundSystem?.SampleDataClass().CreateInstance(format[0], data, size);

}
