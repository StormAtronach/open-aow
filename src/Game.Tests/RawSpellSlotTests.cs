using Aow.Engine;
using Aow.Formats.Schema;
using Aow.Formats.Tree;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Proves that CombatAbilityRangedTokenEvent.SpellId preserves the exact original binary encoding
// for -1 (human non-spell selection), 0 (AI non-spell move, omitted via fallback 0), and positive
// spell ids, while SpellId.FromRawOrNull maps every value at or below zero to null and builds a
// typed SpellId only for a real spell.
[Collection("Engine")]
[EngineState]
public sealed class RawSpellSlotTests
{
    private static readonly FormatSchema s_schema = FormatSchema.Current;

    private static EnginePersistableFactory Factory => field ??= new(EngineFixture.Engine);

    // Fixed expected original binary images matching pre-fold OptionalId("SpellId", ..., fallback: 0).
    // Property ids: 10=TokenCounter(i32, default -1), 30=AbilityId(i32),
    // 31=SpellId(i32, omitted on 0), 32=TargetX(u16), 33=TargetY(u16),
    // 34=SourceX(u16), 35=SourceY(u16).
    public static TheoryData<int, bool, byte[]> TokenPersistenceCases() => new()
    {
        {
            -1,
            false,
            [
                0x07,
                0x0A, 0x00, 0x1E, 0x04, 0x1F, 0x08, 0x20, 0x0C, 0x21, 0x0E, 0x22, 0x10, 0x23, 0x12,
                0xFF, 0xFF, 0xFF, 0xFF,
                0x16, 0x00, 0x00, 0x00,
                0xFF, 0xFF, 0xFF, 0xFF,
                0x0E, 0x00, 0x0C, 0x00, 0x0A, 0x00, 0x0C, 0x00,
            ]
        },
        {
            0,
            false,
            [
                0x06,
                0x0A, 0x00, 0x1E, 0x04, 0x20, 0x08, 0x21, 0x0A, 0x22, 0x0C, 0x23, 0x0E,
                0xFF, 0xFF, 0xFF, 0xFF,
                0x16, 0x00, 0x00, 0x00,
                0x0E, 0x00, 0x0C, 0x00, 0x0A, 0x00, 0x0C, 0x00,
            ]
        },
        {
            50,
            true,
            [
                0x07,
                0x0A, 0x00, 0x1E, 0x04, 0x1F, 0x08, 0x20, 0x0C, 0x21, 0x0E, 0x22, 0x10, 0x23, 0x12,
                0xFF, 0xFF, 0xFF, 0xFF,
                0x34, 0x00, 0x00, 0x00,
                0x32, 0x00, 0x00, 0x00,
                0x0E, 0x00, 0x0C, 0x00, 0x0A, 0x00, 0x0C, 0x00,
            ]
        },
    };

    [Fact]
    public void FromRawOrNullMapsSentinelsToNullAndPreservesRealSpell()
    {
        Assert.Null(SpellId.FromRawOrNull(-1));
        Assert.Null(SpellId.FromRawOrNull(-100));
        Assert.Null(SpellId.FromRawOrNull(0));
        Assert.Equal(SpellId.Flood, SpellId.FromRawOrNull(SpellId.Flood.Value));
        Assert.Equal(SpellId.Fireball, SpellId.FromRawOrNull(SpellId.Fireball.Value));
    }

    [Fact]
    public void SpellControlLookupThroughFromRawOrNullSkipsSentinelsAndSlotZero()
    {
        using ImageLibraryManager imageLibraryManager = new(null);
        GamePack pack = EngineFixture.CreateGamePack(imageLibraryManager);
        using IDisposable packScope = EngineFixture.UsePack(pack);

        Flood registeredSpell = new(null, holder: EngineFixture.Engine);
        pack.SpellControl.RegisterSpell(registeredSpell);
        Flood slotZeroSentinel = new(null, holder: EngineFixture.Engine);
        pack.SpellControl.RegisteredSpells[0] = slotZeroSentinel;
        try
        {
            Assert.Null(pack.SpellControl[SpellId.FromRawOrNull(-1)]);
            Assert.Null(pack.SpellControl[SpellId.FromRawOrNull(0)]);
            Assert.Same(registeredSpell, pack.SpellControl[SpellId.FromRawOrNull(SpellId.Flood.Value)]);
        }
        finally
        {
            pack.SpellControl.RegisteredSpells[0] = null;
        }
    }

    [Theory]
    [MemberData(nameof(TokenPersistenceCases))]
    public void CombatAbilityRangedTokenEventMatchesPreFoldStoredBytesAndRoundTrips(int rawSpell, bool isRealSpell, byte[] expectedBytes)
    {
        CombatAbilityRangedTokenEvent before = new(null)
        {
            Holder = EngineFixture.Engine,
            AbilityId = isRealSpell ? AbilityId.SpellCasting : AbilityId.Archery,
            SpellId = rawSpell,
            SourceX = 10,
            SourceY = 12,
            TargetX = 14,
            TargetY = 12,
        };

        SchemaClass tokenClass = s_schema.Get("CombatAbilityRangedTokenEvent");
        ObjectNode tree = TreeWriter.Write(before, factory: Factory);
        byte[] actualBytes = OriginalBackend.Write(tree, classValue: tokenClass, schema: s_schema, engine: "tactical");
        Assert.Equal(expectedBytes, actualBytes);

        ObjectNode decodedTree = OriginalBackend.Read(actualBytes, classValue: tokenClass, schema: s_schema, engine: "tactical");
        CombatAbilityRangedTokenEvent after = new(null) { Holder = EngineFixture.Engine };
        TreeReader.Read(decodedTree, objectValue: after, factory: Factory);

        Assert.Equal(rawSpell, after.SpellId);
        SpellId? mapped = SpellId.FromRawOrNull(after.SpellId);
        if (isRealSpell)
        {
            Assert.Equal(SpellId.Flood, mapped);
        }
        else
        {
            Assert.Null(mapped);
        }
    }

    [Fact]
    public void MakeAbilityPathWithSpellCastingDifferentiatesSentinelsAndRealSpells()
    {
        using Point3DList humanPath = new();
        DelphiList<RangedObstacle> humanObstacles = [];
        TacticalTables.MakeAbilityPath(
            CombatSideIndex.Attacker,
            ability: AbilityId.SpellCasting,
            spell: SpellId.FromRawOrNull(-1),
            10,
            10,
            11,
            10,
            path: humanPath,
            obstacles: humanObstacles,
            engine: EngineFixture.Engine);

        using Point3DList aiPath = new();
        DelphiList<RangedObstacle> aiObstacles = [];
        TacticalTables.MakeAbilityPath(
            CombatSideIndex.Attacker,
            ability: AbilityId.SpellCasting,
            spell: SpellId.FromRawOrNull(0),
            10,
            10,
            11,
            10,
            path: aiPath,
            obstacles: aiObstacles,
            engine: EngineFixture.Engine);

        Assert.Equal(3, humanPath.Count);
        Assert.Equal(humanPath.Count, aiPath.Count);
        for (int i = 0; i < humanPath.Count; i++)
        {
            Assert.Equal(humanPath[i]!.X, aiPath[i]!.X);
            Assert.Equal(humanPath[i]!.Y, aiPath[i]!.Y);
            Assert.Equal(humanPath[i]!.Z, aiPath[i]!.Z);
        }

        using Point3DList tremorsPath = new();
        DelphiList<RangedObstacle> tremorsObstacles = [];
        TacticalTables.MakeAbilityPath(
            CombatSideIndex.Attacker,
            ability: AbilityId.SpellCasting,
            spell: SpellId.FromRawOrNull(SpellId.Tremors.Value),
            10,
            10,
            11,
            10,
            path: tremorsPath,
            obstacles: tremorsObstacles,
            engine: EngineFixture.Engine);

        HexGeometry.HexToPixel(11, 10, out int expectedX, out int expectedY);
        Assert.Equal(1, tremorsPath.Count);
        Assert.Equal(expectedX + 12, tremorsPath[0]!.X);
        Assert.Equal(expectedY + 12, tremorsPath[0]!.Y);

        using Point3DList deathRayPath = new();
        DelphiList<RangedObstacle> deathRayObstacles = [];
        TacticalTables.MakeAbilityPath(
            CombatSideIndex.Attacker,
            ability: AbilityId.SpellCasting,
            spell: SpellId.FromRawOrNull(SpellId.DeathRay.Value),
            10,
            10,
            11,
            10,
            path: deathRayPath,
            obstacles: deathRayObstacles,
            engine: EngineFixture.Engine);

        Assert.Equal(5, deathRayPath.Count);
        for (int i = 0; i < deathRayPath.Count; i++)
        {
            Assert.Equal(0, deathRayPath[i]!.Z);
        }
    }
}
