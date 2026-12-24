using Aow.Engine;
using Aow.Formats;
using Aow.Formats.Original;
using Aow.Formats.Tree;
using Aow.Game.AI.Groups;
using Aow.Game.Combat;
using Aow.Game.Events;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Structures;

namespace Aow.Game.Tests;

[Collection("Engine")]
public sealed class IdPersistenceTests
{
    private static EnginePersistableFactory Factory => field ??= new(EngineFixture.Engine);

    [Fact]
    public void PlayerBytesRoundTripEveryRecordedWidth()
    {
        foreach (IdWidth width in new[] { IdWidth.UnsignedByte, IdWidth.Byte, IdWidth.SByte })
        {
            for (int stored = 0; stored <= 255; stored++)
            {
                if (stored is > 127 and < 255)
                {
                    continue;
                }

                RoundTrip(PlayerId.FromOriginal(stored), width);
            }
        }
    }

    [Fact]
    public void CombatPlayerAndRaceBytesRoundTripAllRecordedByteWidths()
    {
        foreach (IdWidth width in new[] { IdWidth.UnsignedByte, IdWidth.Byte, IdWidth.SByte })
        {
            for (int stored = 0; stored <= 255; stored++)
            {
                if (stored is > 127 and < 255)
                {
                    continue;
                }

                RoundTrip(CombatPlayerId.FromOriginal(stored), width);
                RoundTrip(RaceId.FromOriginal(stored), width);
            }
        }
    }

    [Fact]
    public void CombatObjectBytesRoundTripAsRequiredIds()
    {
        for (int stored = 0; stored <= 255; stored++)
        {
            RoundTripRequired(CombatObjectId.FromInt32(stored), width: IdWidth.Byte);
        }
    }

    [Fact]
    public void SignedByteCombatObject255StaysPresent()
    {
        foreach (IdWidth width in new[] { IdWidth.SByte })
        {
            RoundTripRequired(CombatObjectId.FromInt32(255), width: width);
        }
    }

    [Fact]
    public void Int32IdsRoundTripTheirNoneAndEdgeValues()
    {
        foreach (int stored in new[] { int.MinValue, -2, -1, 0, 1, 127, 128, 255, 268_435_455, int.MaxValue })
        {
            RoundTrip(UnitId.FromOriginal(stored), width: IdWidth.Int32);
            RoundTrip(GroupId.FromOriginal(stored), width: IdWidth.Int32);
            RoundTripRequired(ItemId.FromInt32(stored), width: IdWidth.Int32);
            RoundTrip(StructureId.FromOriginal(stored), width: IdWidth.Int32);
            RoundTrip(EnchantmentId.FromOriginal(stored), width: IdWidth.Int32);
            RoundTrip(EventLogId.FromOriginal(stored), width: IdWidth.Int32);
            RoundTrip(LibraryId.FromOriginal(stored), width: IdWidth.Int32);
            RoundTrip(ScenarioId.FromOriginal(stored), width: IdWidth.Int32);
            RoundTrip(SpellId.FromOriginal(stored), width: IdWidth.Int32);
            RoundTrip(AbilityId.FromOriginal(stored), width: IdWidth.Int32);
            RoundTrip(UnitTypeId.FromOriginal(stored), width: IdWidth.Int32);
            RoundTrip(CpuId.FromOriginal(stored), width: IdWidth.Int32);
        }
        foreach (int stored in new[] { -2, -1, 0, 1, 12, 127, 128, 200, 255 })
        {
            RoundTrip(PlayerId.FromOriginal(stored), width: IdWidth.Int32);
        }
    }

    [Fact]
    public void UInt16AbilitiesRoundTripEveryLowByteAndTheSentinel()
    {
        for (int stored = 0; stored <= 255; stored++)
        {
            AbilityId? ability = AbilityId.FromInt32(stored);
            RoundTrip(ability, width: IdWidth.UInt16, none: -1);
        }
        RoundTrip<AbilityId>(null, width: IdWidth.UInt16, none: -1);
        AbilityId? edge = AbilityId.FromInt32(65_534);
        RoundTrip(edge, width: IdWidth.UInt16, none: -1);
    }

    [Fact]
    public void OptionalFallbackKeepsMissingMemberBehavior()
    {
        OptionalProbe<PlayerId> before = new(PlayerId.FromInt32(7), width: IdWidth.Byte, fallback: 7);
        ObjectNode tree = TreeWriter.Write(before, factory: Factory);
        Assert.Null(tree.Find("Value"));
        OptionalProbe<PlayerId> after = new(null, width: IdWidth.Byte, fallback: 7);
        TreeReader.Read(tree, objectValue: after, factory: Factory);
        Assert.Equal(PlayerId.FromInt32(7), after.Value);
    }

    [Fact]
    public void OptionalStoredNoneFallbackOmitsTheMember()
    {
        foreach (IdWidth width in new[] { IdWidth.UnsignedByte, IdWidth.Byte })
        {
            OptionalProbe<CombatPlayerId> before = new(null, width, fallback: 255);
            ObjectNode tree = TreeWriter.Write(before, factory: Factory);
            Assert.Null(tree.Find("Value"));
        }

        OptionalProbe<PlayerId> player = new(null, width: IdWidth.UnsignedByte, fallback: 255);
        Assert.Null(TreeWriter.Write(player, factory: Factory).Find("Value"));
    }

    [Fact]
    public void RequiredNoneLoadIsRefused()
    {
        RequiredProbe<PlayerId> before = new(PlayerId.FromInt32(-1), width: IdWidth.Byte);
        ObjectNode tree = TreeWriter.Write(before, factory: Factory);
        RequiredProbe<PlayerId> after = new(default, width: IdWidth.Byte);
        _ = Assert.Throws<InvalidOperationException>(() => TreeReader.Read(tree, objectValue: after, factory: Factory));
    }

    [Fact]
    public void RequiredPlayerInt32Stored255IsRefused()
    {
        ObjectNode tree = TreeWriter.Write(new Int32Probe(255), factory: Factory);
        RequiredProbe<PlayerId> after = new(default, width: IdWidth.Int32);
        ConversionException error = Assert.Throws<ConversionException>(() => TreeReader.Read(tree, objectValue: after, factory: Factory));
        Assert.Contains("Value", error.Message, comparisonType: StringComparison.Ordinal);
        Assert.Contains("255", error.Message, comparisonType: StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(300)]
    [InlineData(255)]
    public void APlayerByteThatDoesNotFitIsRefused(int stored)
    {
        ObjectNode tree = new(null, slot: null);
        tree.Add("Value", new IntegerNode(1, signed: true, value: stored, mapping: IntegerMapping.TwosComplement));
        OptionalProbe<PlayerId> after = new(null, width: IdWidth.UnsignedByte);
        ConversionException error = Assert.Throws<ConversionException>(() => TreeReader.Read(tree, objectValue: after, factory: Factory));
        Assert.Equal("root.Value", error.Diagnostic.Path);
        Assert.Equal(stored.ToString(System.Globalization.CultureInfo.InvariantCulture), error.Diagnostic.Value);
        if (stored == byte.MaxValue)
        {
            Assert.Contains("Version 11", error.Message, comparisonType: StringComparison.Ordinal);
        }
    }

    [Fact]
    public void RequiredAbilityUInt16NoneIsRefused()
    {
        RequiredProbe<AbilityId> before = new(AbilityId.FromInt32(65_535), width: IdWidth.UInt16);
        ObjectNode tree = TreeWriter.Write(before, factory: Factory);
        RequiredProbe<AbilityId> after = new(default, width: IdWidth.UInt16);
        _ = Assert.Throws<InvalidOperationException>(() => TreeReader.Read(tree, objectValue: after, factory: Factory));
    }

    [Fact]
    public void OptionalAbilityUInt16Present65535UsesDocumentedCollision()
    {
        OptionalProbe<AbilityId> before = new(AbilityId.FromInt32(65_535), width: IdWidth.UInt16);
        ObjectNode tree = TreeWriter.Write(before, factory: Factory);
        if (tree.Find("Value") is IntegerNode stored)
        {
            Assert.Equal(65_535, stored.Value);
        }
        OptionalProbe<AbilityId> after = new(default, width: IdWidth.UInt16);
        TreeReader.Read(tree, objectValue: after, factory: Factory);
        Assert.Null(after.Value);
    }

    [Fact]
    public void OptionalByteWithoutDistinctNoneIsRefused()
    {
        foreach (IdWidth width in new[] { IdWidth.UnsignedByte, IdWidth.Byte, IdWidth.SByte })
        {
            OptionalProbe<CombatObjectId> before = new(null, width: width);
            _ = Assert.Throws<InvalidOperationException>(() => TreeWriter.Write(before, factory: Factory));
        }
    }

    [Fact]
    public void RawIdWritesZeroAndRefusesStoredNone()
    {
        RawRequiredProbe<AbilityId> zeroBefore = new(AbilityId.Walking, width: IdWidth.Int32);
        ObjectNode zeroTree = TreeWriter.Write(zeroBefore, factory: Factory);
        IntegerNode storedZero = Assert.IsType<IntegerNode>(zeroTree.Find("Value"));
        Assert.Equal(0, storedZero.Value);
        RawRequiredProbe<AbilityId> zeroAfter = new(AbilityId.Archery, width: IdWidth.Int32);
        TreeReader.Read(zeroTree, objectValue: zeroAfter, factory: Factory);
        Assert.Equal(AbilityId.Walking, zeroAfter.Value);

        RawRequiredProbe<AbilityId> positiveBefore = new(AbilityId.Archery, width: IdWidth.Int32);
        ObjectNode positiveTree = TreeWriter.Write(positiveBefore, factory: Factory);
        RawRequiredProbe<AbilityId> positiveAfter = new(default, width: IdWidth.Int32);
        TreeReader.Read(positiveTree, objectValue: positiveAfter, factory: Factory);
        Assert.Equal(AbilityId.Archery, positiveAfter.Value);

        RawRequiredProbe<AbilityId> noneBefore = new(AbilityId.FromInt32(-1), width: IdWidth.Int32);
        ObjectNode noneTree = TreeWriter.Write(noneBefore, factory: Factory);
        RawRequiredProbe<AbilityId> noneAfter = new(default, width: IdWidth.Int32);
        _ = Assert.Throws<InvalidOperationException>(() => TreeReader.Read(noneTree, objectValue: noneAfter, factory: Factory));
    }

    [Fact]
    public void RawOptionalIdWritesZeroForNullAndRoundTrips()
    {
        RawOptionalProbe<SpellId> nullBefore = new(null, width: IdWidth.Int32);
        ObjectNode nullTree = TreeWriter.Write(nullBefore, factory: Factory);
        IntegerNode storedZero = Assert.IsType<IntegerNode>(nullTree.Find("Value"));
        Assert.Equal(0, storedZero.Value);
        RawOptionalProbe<SpellId> nullAfter = new(SpellId.Terror, width: IdWidth.Int32);
        TreeReader.Read(nullTree, objectValue: nullAfter, factory: Factory);
        Assert.Null(nullAfter.Value);

        RawOptionalProbe<SpellId> presentBefore = new(SpellId.Terror, width: IdWidth.Int32);
        ObjectNode presentTree = TreeWriter.Write(presentBefore, factory: Factory);
        RawOptionalProbe<SpellId> presentAfter = new(null, width: IdWidth.Int32);
        TreeReader.Read(presentTree, objectValue: presentAfter, factory: Factory);
        Assert.Equal(SpellId.Terror, presentAfter.Value);
    }

    [Fact]
    public void OptionalAbilityWithZeroFallbackMatchesInt32OwnFormatBytes()
    {
        foreach (int stored in new[] { -1, 0, 52 })
        {
            ObjectNode legacyTree = TreeWriter.Write(new Int32Probe(stored), factory: Factory);
            OptionalProbe<AbilityId> optionalBefore = new(AbilityId.FromOriginal(stored), width: IdWidth.Int32, fallback: 0);
            ObjectNode optionalTree = TreeWriter.Write(optionalBefore, factory: Factory);
            Assert.Equal(legacyTree.Find("Value") is IntegerNode left ? left.Value : null, optionalTree.Find("Value") is IntegerNode right ? right.Value : (long?)null);

            OptionalProbe<AbilityId> loaded = new(AbilityId.NaturesBlessing, width: IdWidth.Int32, fallback: 0);
            TreeReader.Read(optionalTree, objectValue: loaded, factory: Factory);
            Assert.Equal(AbilityId.FromOriginal(stored), loaded.Value);
        }
    }

    private static void RoundTrip<T>(T? expected, IdWidth width, int? none = null) where T : struct, IOptionalOriginalId<T>
    {
        OptionalProbe<T> before = new(expected, width);
        ObjectNode tree = TreeWriter.Write(before, factory: Factory);
        if (expected is null && tree.Find("Value") is null)
        {
            OptionalProbe<T> missing = new(default, width);
            TreeReader.Read(tree, objectValue: missing, factory: Factory);
            Assert.Equal(expected, missing.Value);
            return;
        }

        IntegerNode stored = Assert.IsType<IntegerNode>(tree.Find("Value"));
        int original = expected?.OriginalValue ?? none ?? T.NoneValue;
        long expectedStored = width switch
        {
            IdWidth.UnsignedByte => unchecked((sbyte)original),
            IdWidth.Byte => unchecked((byte)original),
            IdWidth.SByte => unchecked((sbyte)original),
            IdWidth.UInt16 => unchecked((ushort)original),
            IdWidth.Int32 => original,
            _ => throw new ArgumentOutOfRangeException(nameof(width)),
        };
        Assert.Equal(expectedStored, stored.Value);
        OptionalProbe<T> after = new(default, width);
        TreeReader.Read(tree, objectValue: after, factory: Factory);
        Assert.Equal(expected, after.Value);
    }

    private static void RoundTripRequired<T>(T expected, IdWidth width) where T : struct, IOriginalId<T>
    {
        RequiredProbe<T> before = new(expected, width);
        ObjectNode tree = TreeWriter.Write(before, factory: Factory);
        if (expected.OriginalValue == 0 && tree.Find("Value") is null)
        {
            RequiredProbe<T> zero = new(default, width);
            TreeReader.Read(tree, objectValue: zero, factory: Factory);
            Assert.Equal(expected, zero.Value);
            return;
        }
        IntegerNode stored = Assert.IsType<IntegerNode>(tree.Find("Value"));
        long expectedStored = width switch
        {
            IdWidth.UnsignedByte => unchecked((sbyte)expected.OriginalValue),
            IdWidth.Byte => unchecked((byte)expected.OriginalValue),
            IdWidth.SByte => expected.OriginalValue,
            IdWidth.UInt16 => unchecked((ushort)expected.OriginalValue),
            IdWidth.Int32 => expected.OriginalValue,
            _ => throw new ArgumentOutOfRangeException(nameof(width)),
        };
        Assert.Equal(expectedStored, stored.Value);
        RequiredProbe<T> after = new(default, width);
        TreeReader.Read(tree, objectValue: after, factory: Factory);
        Assert.Equal(expected, after.Value);
    }

    private sealed class OptionalProbe<T>(T? value, IdWidth width, int? fallback = null) : IPersistable where T : struct, IOptionalOriginalId<T>
    {
        public T? Value { get; private set; } = value;

        public void Persist(IPersister persister) => Value = persister.OptionalId("Value", value: Value, width, fallback: fallback);
    }

    private sealed class Int32Probe(int value) : IPersistable
    {
        public int Value { get; private set; } = value;

        public void Persist(IPersister persister) => Value = persister.Int32("Value", Value);
    }

    private sealed class RequiredProbe<T>(T value, IdWidth width) : IPersistable where T : struct, IOriginalId<T>
    {
        public T Value { get; private set; } = value;

        public void Persist(IPersister persister) => Value = persister.Id("Value", value: Value, width);
    }

    private sealed class RawRequiredProbe<T>(T value, IdWidth width) : IPersistable where T : struct, IOriginalId<T>
    {
        public T Value { get; private set; } = value;

        public void Persist(IPersister persister) => Value = persister.RawId("Value", value: Value, width);
    }

    private sealed class RawOptionalProbe<T>(T? value, IdWidth width) : IPersistable where T : struct, IOptionalOriginalId<T>
    {
        public T? Value { get; private set; } = value;

        public void Persist(IPersister persister) => Value = persister.RawOptionalId("Value", value: Value, width);
    }
}
