using System.Reflection;
using Aow.Game.Audio;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

/// <summary>
/// The Engine collection fixture writes back each Startup mark whose Initialize method belongs to a
/// type in its static snapshot, and leaves every other unit's mark alone.
/// </summary>
public sealed class EngineFixtureMarkTests
{
    [Fact]
    public void RecordingHostRestoresExactlyTheMarksWhoseOwnerTypeIsInTheSnapshot()
    {
        Assert.NotEmpty(Startup.Units);
        IReadOnlyList<Type> snapshotTypes = EngineFixture.RecordingHost.SnapshotTypes;
        bool[] savedMarks = Startup.SnapshotInitialized();
        SoundSystemList? savedSoundSystems = AudioHost.SoundSystems;
        SongPlayer? savedSongPlayer = AudioHost.SongPlayer;
        SampleList? savedSampleList = AudioHost.SampleList;
        SampleDataList? savedSampleData = AudioHost.SampleDataList;
        object? savedClasses = Classes();
        Dictionary<PropertyInfo, object?> savedGraphics = GraphicsProperties();
        GamePack? savedPack = GamePack.Current;
        StrategicMap? savedMap = StrategicMap.Current;
        try
        {
            AudioHost.SoundSystems = null;
            AudioHost.SongPlayer = null;
            AudioHost.SampleList = null;
            SetClasses(value: null);

            bool[] inSnapshot = new bool[Startup.Units.Length];
            for (int index = 0; index < Startup.Units.Length; index++)
            {
                Type owner = Startup.Units[index].Initialize?.Method.DeclaringType
                    ?? throw new InvalidOperationException($"Startup unit {Startup.Units[index].Name} has no Initialize owner.");
                inSnapshot[index] = snapshotTypes.Contains(owner);
                if (inSnapshot[index])
                {
                    Startup.SetUnitInitialized(index, value: false);
                }
            }

            bool[] before = Startup.SnapshotInitialized();
            {
                using EngineFixture.RecordingHost host = new("marks");
                Startup.InitializeAll();
                for (int index = 0; index < Startup.Units.Length; index++)
                {
                    if (Startup.IsUnitInitialized(index) == before[index])
                    {
                        // A unit that was already initialized before the scope stays true through
                        // InitializeAll. Flipping it here verifies whether Dispose restores it.
                        Startup.SetUnitInitialized(index, value: !before[index]);
                    }

                    Assert.Equal(!before[index], actual: Startup.IsUnitInitialized(index));
                }
            }

            for (int index = 0; index < Startup.Units.Length; index++)
            {
                bool expected = inSnapshot[index] ? before[index] : !before[index];
                bool actual = Startup.IsUnitInitialized(index);
                Assert.True(actual == expected,
                    userMessage: $"unit {Startup.Units[index].Name} ({Startup.Units[index].Initialize?.Method.DeclaringType?.Name}): inSnapshot={inSnapshot[index]} before={before[index]} expected={expected} actual={actual}");
            }

            Assert.Null(AudioHost.SoundSystemsOrNull);
            Assert.Null(AudioHost.SongPlayerOrNull);
            Assert.Null(AudioHost.SampleListOrNull);
            Assert.Null(Classes());
            Assert.Same(savedSampleData, AudioHost.SampleDataList);
        }
        finally
        {
            RestoreGraphics(savedGraphics);
            AudioHost.SoundSystems = savedSoundSystems;
            AudioHost.SongPlayer = savedSongPlayer;
            AudioHost.SampleList = savedSampleList;
            AudioHost.SampleDataList = savedSampleData;
            SetClasses(value: savedClasses);
            for (int index = 0; index < savedMarks.Length && index < Startup.Units.Length; index++)
            {
                Startup.SetUnitInitialized(index, value: savedMarks[index]);
            }

            GamePack.Current = savedPack;
            StrategicMap.Current = savedMap;
        }
    }

    private static object? Classes()
        => typeof(ImageLibraries).GetProperty(nameof(ImageLibraries.LibraryImageClasses), bindingAttr: BindingFlags.Static | BindingFlags.Public)!.GetValue(null);

    private static void SetClasses(object? value)
        => typeof(ImageLibraries).GetProperty(nameof(ImageLibraries.LibraryImageClasses), bindingAttr: BindingFlags.Static | BindingFlags.Public)!.SetValue(null, value);

    private static Dictionary<PropertyInfo, object?> GraphicsProperties()
    {
        Dictionary<PropertyInfo, object?> values = [];
        foreach (PropertyInfo property in typeof(GraphicsState).GetProperties(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (property.GetMethod is not null && property.SetMethod is not null)
            {
                values[property] = property.GetValue(null);
            }
        }

        return values;
    }

    private static void RestoreGraphics(Dictionary<PropertyInfo, object?> saved)
    {
        foreach (KeyValuePair<PropertyInfo, object?> pair in saved)
        {
            object? current = pair.Key.GetValue(null);
            if (current is IDisposable disposable && !ReferenceEquals(current, pair.Value))
            {
                disposable.Dispose();
            }

            pair.Key.SetValue(null, pair.Value);
        }
    }
}
