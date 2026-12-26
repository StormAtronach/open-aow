using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.World.Map;
using Aow.Platform;

namespace Aow.Game.Tests;

/// <summary>
/// One method per shape of a random draw that chooses or times a sound (issue 417). Nothing calls
/// them. <see cref="SoundRandomTests"/> requires the sound draw scan to flag each one, so the scan
/// keeps seeing every shape, and to pass over the pick from the sound generator.
/// </summary>
internal static class SoundDrawShapes
{
    /// <summary>The methods the scan flags, by name.</summary>
    public static readonly IReadOnlyList<string> Flagged =
    [
        nameof(DottedDraw),
        nameof(MapDraw),
        nameof(DistantDraw),
        nameof(DrawAfterThePlayLine),
        nameof(SeedWrite),
        nameof(LibraryPlay),
        nameof(CastSoundsPlay),
        nameof(SfxPlay),
        nameof(WrapperPlay),
        nameof(SongDraw),
        nameof(LambdaDraw),
        nameof(LocalFunctionDraw),
        nameof(SystemRandomDraw),
    ];

    internal static void DottedDraw() => _ = AudioPlayback.PlaySample(AbilityRules.ExplosionSfx[EngineFixture.Engine.Random.Next(2)]);

    internal static void MapDraw(StrategicMap map) => _ = AudioPlayback.PlaySample(AbilityRules.ExplosionSfx[map.Random(2)]);

    internal static void DistantDraw(StrategicMap map)
    {
        int random = EngineFixture.Engine.Random.Next(2);
        int first = map.Day;
        int second = first + 1;
        int third = second + 1;
        int fourth = third + 1;
        int fifth = fourth + 1;
        if (fifth > 0)
        {
            _ = AudioPlayback.PlaySample(AbilityRules.ExplosionSfx[random]);
        }
    }

    internal static void DrawAfterThePlayLine() => _ = AudioPlayback.PlaySample(AbilityRules.ExplosionSfx[0],
            volume: 100,
            looped: false,
            delay: EngineFixture.Engine.Random.Next(10),
            panning: SamplePanning.Center,
            callback: null);

    internal static void SeedWrite(SfxSequence sequence)
    {
        EngineFixture.Engine.Random.Seed = 7;
        _ = sequence.Play();
    }

    internal static void LibraryPlay(SfxLibrary library) => _ = library.Play(EngineFixture.Engine.Random.Next(3));

    internal static void CastSoundsPlay(Spell spell) => _ = spell.CastSounds.Play(EngineFixture.Engine.Random.Next(3));

    internal static void SfxPlay(Sfx[] effects) => _ = effects[EngineFixture.Engine.Random.Next(effects.Length)].Play();

    internal static void WrapperPlay(CombatObject combatObject) => combatObject.PlaySfx(EngineFixture.Engine.Random.Next(3));

    internal static void SongDraw(string[] songs) => _ = AudioPlayback.PlaySong(songs[EngineFixture.Engine.Random.Next(songs.Length)], fadeOut: 2, fadeIn: 0, loop: true);

    internal static void LambdaDraw()
    {
        int[] picks = [.. Enumerable.Range(0, count: 2).Select(_ => EngineFixture.Engine.Random.Next(2))];
        _ = AudioPlayback.PlaySample(AbilityRules.ExplosionSfx[picks[0]]);
    }

    internal static void LocalFunctionDraw()
    {
        _ = AudioPlayback.PlaySample(AbilityRules.ExplosionSfx[Pick()]);

        static int Pick() => EngineFixture.Engine.Random.Next(2);
    }

    internal static void SystemRandomDraw(AudioMixer mixer, WaveData[] samples) => _ = mixer.Play(samples[new Random().Next(samples.Length)]);

    internal static void PickFromTheSoundGenerator() => _ = AudioPlayback.PlaySample(AbilityRules.ExplosionSfx[SoundRandom.Pick(2)]);
}
