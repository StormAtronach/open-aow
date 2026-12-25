using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.World.Map;
using Aow.Platform;

namespace Aow.Game.Tests;

[Collection("Engine")]
[EngineState]
public sealed class PartialDisposalTests
{
    private sealed class ThrowingSampleData : SampleData
    {
        internal ThrowingSampleData() : base(new ConstructionContext(), name: "throwing-data") { }

        internal static bool ThrowOnAddRef { get; set; }

        public override void AddRef()
        {
            if (ThrowOnAddRef)
            {
                throw new InvalidOperationException("sample data add ref");
            }

            base.AddRef();
        }
    }

    // The base Sample construction adds the sample to the host list and then
    // counts its data. A data count that throws leaves a partial SdlSample
    // with no mixer. Disposal removes the sample from the list and the base
    // exception reaches the caller.
    [Fact]
    public void PartialSdlSampleDisposalRemovesTheSampleAndKeepsTheBaseException()
    {
        SampleList? savedSamples = AudioHost.SampleList;
        SampleDataList? savedData = AudioHost.SampleDataList;
        try
        {
            AudioHost.SampleList = [];
            AudioHost.SampleDataList = [];
            ThrowingSampleData data = new();
            ThrowingSampleData.ThrowOnAddRef = true;
            try
            {
                InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => SdlSample.Create(null!, data: data));
                Assert.Equal("sample data add ref", error.Message);
            }
            finally
            {
                ThrowingSampleData.ThrowOnAddRef = false;
            }

            Assert.Empty(AudioHost.SampleList);
        }
        finally
        {
            AudioHost.SampleList = savedSamples;
            AudioHost.SampleDataList = savedData;
        }
    }

    private sealed class PartialCombatMap : CombatMap
    {
        internal static PartialCombatMap? Captured { get; private set; }

        public PartialCombatMap() : base(null, holder: EngineFixture.Engine) { }

        internal static void Reset() => Captured = null;

        public override GameMapMouse CreateMouse()
        {
            Captured = this;
            throw new InvalidOperationException("mouse creation");
        }
    }

    // The CombatMap pre-inherited step stores the map in the engine slot, and
    // the GameMap body then builds its mouse and lists. A mouse failure leaves
    // those lists unset, and disposal of the stored map clears the slot with
    // no second exception.
    [Fact]
    public void PartialCombatMapDisposalClearsTheSlotWithoutASecondException()
    {
        using IDisposable combatScope = EngineFixture.UseCombatMap(null);
        PartialCombatMap.Reset();
        try
        {
            _ = Assert.Throws<InvalidOperationException>(() => new PartialCombatMap());
            PartialCombatMap map = PartialCombatMap.Captured!;
            Assert.Same(map, EngineFixture.Engine.CombatMapOrNull);
            Assert.Null(Record.Exception(map.Dispose));
            Assert.Null(EngineFixture.Engine.CombatMapOrNull);
        }
        finally
        {
            PartialCombatMap.Reset();
        }
    }
}
