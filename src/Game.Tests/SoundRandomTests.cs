using Aow.Game.Audio;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 417, deviations.md section 10: a sound picks its sample from a generator of its own, so a
/// sample pick never moves the RandSeed the AI draws from. Under the emulation switch the pick draws
/// from RandSeed, as the original's does.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class SoundRandomTests
{
    private static int[] Picks(int count)
    {
        int[] picks = new int[count];
        for (int i = 0; i < count; i++)
        {
            picks[i] = SoundRandom.Pick(7, emulate: false);
        }

        return picks;
    }

    [Fact]
    public void APortPickLeavesRandSeedAloneAndRepeatsAfterARestart()
    {
        int saved = EngineFixture.Engine.Random.Seed;
        try
        {
            EngineFixture.Engine.Random.Seed = 12_345;
            SoundRandom.Restart();
            int[] first = Picks(32);
            Assert.Equal(12_345, EngineFixture.Engine.Random.Seed);
            SoundRandom.Restart();
            Assert.Equal(first, Picks(32));
            Assert.All(first, pick => Assert.InRange(pick, 0, 6));
            Assert.True(first.Distinct().Count() > 1);
        }
        finally
        {
            EngineFixture.Engine.Random.Seed = saved;
        }
    }

    [Fact]
    public void AnEmulatedPickDrawsFromRandSeed()
    {
        int saved = EngineFixture.Engine.Random.Seed;
        try
        {
            EngineFixture.Engine.Random.Seed = 12_345;
            int expected = EngineFixture.Engine.Random.Next(7);
            int after = EngineFixture.Engine.Random.Seed;
            EngineFixture.Engine.Random.Seed = 12_345;
            Assert.Equal(expected, SoundRandom.Pick(7, emulate: true));
            Assert.Equal(after, EngineFixture.Engine.Random.Seed);
        }
        finally
        {
            EngineFixture.Engine.Random.Seed = saved;
        }
    }

    // A method that both draws from a game generator and plays a sound, with the reason it stays:
    // the draw chooses and times no sound, or the draw is a presentation draw that issue 457 moves.
    // The scan fails on a site missing here and on an entry that no longer matches a site, so the
    // list only shrinks.
    private static readonly (string Site, string Reason)[] s_drawsBesideASound =
    [
        ("BattleEffectSprite.NewFrame", "The draws set path point counts, spawn counts and Done. They do not choose a sample or the frame of a sound. The effect sounds take the constant samples 0 and 1."),
        ("AnimateHero.ExecuteTokenEvent", "The hero comes from the saved map generator. The cast sound takes the constant sample 0."),
        ("AnimateRuins.ExecuteTokenEvent", "The count and kind of the risen units come from the saved map generator. The city effects play the constant sample 0."),
        ("CombatAbilityRangedTokenEvent.Execute", "Strike outcomes, obstacles and the pause between strikes come from the saved map generator, which also seeds RandSeed for the effects. The cast sounds take the constant samples 0 and 2."),
        ("Crusade.ExecuteTokenEvent", "Which armies join and their units come from the saved map generator. The cast sound takes the constant sample 0."),
        ("DisjunctionTokenEvent.Process", "The dispel chance comes from the saved map generator. The cast sound takes the constant sample 0."),
        ("DispelMagicAbilityTokenEvent.Execute", "The dispel chance comes from the saved map generator. The ability sound takes the constant sample 0."),
        ("ResurrectHero.ExecuteTokenEvent", "The hero comes from the saved map generator. The cast sound takes the constant sample 0."),
        ("TornadoTokenEvent.Process", "A chance per army comes from the saved map generator. The cast sounds take the constant samples 0 and 1."),
        ("TownQuake.ExecuteTokenEvent", "The damage chance comes from the saved map generator. The city effects play the constant sample 0."),
    ];

    // The methods that pick a sound from the sound generator: the two SfxSequence.Play overloads
    // and the six picks outside them. They show that the scan sees the calls it looks for.
    private static readonly string[] s_soundPicks =
    [
        "SfxSequence.Play",
        "FireStorm.UpdateStorm",
        "Structure.ShowRazeAnimation",
        "Anarchy.ShowAnimation",
        "AnimateRuins.ShowAnimation",
        "PrisonersJoinEventLog.Cancel",
        "CombatMapEvents.CombatMapActivateMap",
    ];

    // The methods that both draw from a game generator and play a sound, with what they draw and
    // play, and the methods that pick from the sound generator beside a play.
    private static (List<string> Found, List<string> Picks) Scan(IEnumerable<string> assemblies)
    {
        (IReadOnlyList<SoundDrawScan.MethodCalls> methods, IReadOnlySet<string> wrappers) = SoundDrawScan.Read(AppContext.BaseDirectory, assemblies);
        bool IsPlay(SoundDrawScan.Callee callee) => SoundDrawScan.IsAudioPlay(callee) || wrappers.Contains(callee.Name);

        List<string> found = [];
        List<string> picks = [];
        foreach ((string site, IReadOnlyList<SoundDrawScan.Callee> callees) in methods)
        {
            SoundDrawScan.Callee[] plays = [.. callees.Where(IsPlay).Distinct()];
            if (plays.Length == 0)
            {
                continue;
            }

            if (callees.Any(SoundDrawScan.IsPick))
            {
                picks.Add(site);
            }

            SoundDrawScan.Callee[] draws = [.. callees.Where(SoundDrawScan.IsDraw).Distinct()];
            if (draws.Length != 0)
            {
                found.Add($"{site}: draws {string.Join(", ", values: draws)}, plays {string.Join(", ", values: plays)}");
            }
        }

        found.Sort(StringComparer.Ordinal);
        return (found, picks);
    }

    private static string SiteOf(string finding) => finding[..finding.IndexOf(':', comparisonType: StringComparison.Ordinal)];

    // Issue 417: a random draw that chooses or times a sound comes from the sound generator. The
    // scan reads the IL of every product assembly, so a draw is found on any receiver and under
    // any spelling (Random, DelphiRandomGenerator.Next, StrategicMap.Random, a seed write,
    // System.Random), and a play is found in every shape (AudioPlayback.PlaySample and PlaySong,
    // the Play members of Sfx, SfxLibrary, SfxSequence and Sample, and the product's Play wrappers
    // such as PlaySfx), wherever the two sit in one source method, lambdas and local functions
    // included. A draw in a callee is outside its reach: the move sound's sequences are held by the
    // census of issue 417 instead.
    [Fact]
    public void EverySoundPickInTheGameTakesTheSoundGenerator()
    {
        (List<string> found, List<string> picks) = Scan(SoundDrawScan.ProductAssemblies);
        HashSet<string> allowed = [.. s_drawsBesideASound.Select(entry => entry.Site)];
        List<string> unallowed = [.. found.Where(finding => !allowed.Contains(SiteOf(finding)))];
        List<string> stale = [.. allowed.Where(site => !found.Any(finding => SiteOf(finding) == site))];
        if (unallowed.Count != 0 || stale.Count != 0)
        {
            Assert.Fail($"Draws beside a sound:{Environment.NewLine}{string.Join(Environment.NewLine, values: unallowed)}{Environment.NewLine}Stale allow list entries: {string.Join(", ", values: stale)}");
        }
        Assert.Equal(s_soundPicks.Order(StringComparer.Ordinal), picks.Distinct().Order(StringComparer.Ordinal));
    }

    // The scan flags every shape in SoundDrawShapes and passes over its pick from the sound
    // generator. The product assemblies are read too, for their Play wrappers.
    [Fact]
    public void TheSoundDrawScanFlagsEveryShapeOfASoundDraw()
    {
        (List<string> found, List<string> picks) = Scan([.. SoundDrawScan.ProductAssemblies, "Aow.Game.Tests"]);
        string prefix = nameof(SoundDrawShapes) + ".";
        Assert.Equal(SoundDrawShapes.Flagged.Select(name => prefix + name).Order(StringComparer.Ordinal),
            found.Select(SiteOf).Where(site => site.StartsWith(prefix, comparisonType: StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        Assert.Contains(prefix + "PickFromTheSoundGenerator", collection: picks);
    }
}
