using Aow.Engine.Nodes;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;

namespace Aow.Game.Tests;

// Issue 343. A load builds fog while the map is still seated on Player1. The playing seat is
// written afterwards. With the emulation switch off, the loaded-map start rebuilds that seat's
// fog. The switch keeps the constructor-seat plane.
[Collection("Engine")]
[EngineState]
public sealed class SeatedFogLoadTests
{
    [Fact]
    public void AReloadSeatedOnPlayer2MatchesContinuousFog()
    {
        using HeldUnitResource heldResource = HoldUnitResource();
        using IDisposable vision = HoldVisionAbility();
        using EmulatedOriginalBugs emulation = new(isOn: false);
        byte[] image;
        int continuousCenter;
        int continuousCorner;
        using (FogMap continuous = new())
        {
            continuous.PlacePlayer2Army(x: 8, y: 8, resource: heldResource.Resource);
            continuous.Map.SeatedPlayer = PlayerId.Player2;
            continuous.Map.UpdateVisibility();
            continuousCenter = continuous.Field(8, 8).FogCount;
            continuousCorner = continuous.Field(0, 0).FogCount;
            Assert.True(continuousCenter > 0);
            Assert.Equal(0, continuousCorner);
            Assert.False(continuous.Map.FoggedForPlayer(8, 8, L: 0, player: PlayerId.Player2));
            image = EngineFixture.Engine.WriteObjectImage(continuous.Map, progress: null, classTable: "game");
        }

        using FogMap loaded = new();
        EngineFixture.Engine.ReadObjectImage(image, objectValue: loaded.Map, progress: null, classTable: "game");
        loaded.Map.ExplorationEnabled = false;
        Assert.Equal(PlayerId.Player1, loaded.Map.SeatedPlayer);
        ArmyHexSprite loadedSprite = loaded.Field(8, 8).GetArmyHexSprite()
            ?? throw new InvalidOperationException("The loaded field has no army.");
        Army loadedArmy = loadedSprite.Army ?? throw new InvalidOperationException("The loaded sprite has no army.");
        Assert.Equal(PlayerId.Player2, loadedArmy.Player);
        _ = Assert.Single(loadedArmy.Units);
        // The image does not carry the activated bit. Activation sets it while the seat is still Player1.
        loadedArmy.Status |= ArmyStatuses.Activated;
        loaded.Map.UpdateVisibility();
        loaded.SeatTheLocalHuman();
        Assert.Equal(PlayerId.Player2, loaded.Map.SeatedPlayer);
        loaded.Map.RebuildSeatedFog();

        Assert.Equal(continuousCenter, loaded.Field(8, 8).FogCount);
        Assert.Equal(continuousCorner, loaded.Field(0, 0).FogCount);
        Assert.False(loaded.Map.FoggedForPlayer(8, 8, L: 0, player: PlayerId.Player2));
        Assert.True(loaded.Map.FoggedForPlayer(0, 0, L: 0, player: PlayerId.Player2));
    }

    [Fact]
    public void AnEmulatingReloadKeepsTheConstructorSeatFog()
    {
        using HeldUnitResource heldResource = HoldUnitResource();
        using IDisposable vision = HoldVisionAbility();
        using EmulatedOriginalBugs emulation = new(isOn: true);
        byte[] image;
        using (FogMap continuous = new())
        {
            continuous.PlacePlayer2Army(x: 8, y: 8, resource: heldResource.Resource);
            continuous.Map.SeatedPlayer = PlayerId.Player2;
            continuous.Map.UpdateVisibility();
            Assert.True(continuous.Field(8, 8).FogCount > 0);
            image = EngineFixture.Engine.WriteObjectImage(continuous.Map, progress: null, classTable: "game");
        }

        using FogMap loaded = new();
        EngineFixture.Engine.ReadObjectImage(image, objectValue: loaded.Map, progress: null, classTable: "game");
        loaded.Map.ExplorationEnabled = false;
        Army loadedArmy = (loaded.Field(8, 8).GetArmyHexSprite()
            ?? throw new InvalidOperationException("The loaded field has no army.")).Army
            ?? throw new InvalidOperationException("The loaded sprite has no army.");
        // The image does not carry the activated bit. Activation sets it while the seat is still Player1.
        loadedArmy.Status |= ArmyStatuses.Activated;
        loaded.Map.UpdateVisibility();
        int constructorFog = loaded.Field(8, 8).FogCount;
        loaded.SeatTheLocalHuman();
        loaded.Map.RebuildSeatedFog();

        Assert.Equal(PlayerId.Player2, loaded.Map.SeatedPlayer);
        Assert.Equal(constructorFog, loaded.Field(8, 8).FogCount);
        Assert.Equal(0, constructorFog);
    }

    [Fact]
    public void RebuildSeatedFogKeepsStoredExploredBits()
    {
        using HeldUnitResource heldResource = HoldUnitResource();
        using IDisposable vision = HoldVisionAbility();
        using EmulatedOriginalBugs emulation = new(isOn: false);
        byte[] image;
        using (FogMap continuous = new())
        {
            continuous.PlacePlayer2Army(x: 8, y: 8, resource: heldResource.Resource);
            image = EngineFixture.Engine.WriteObjectImage(continuous.Map, progress: null, classTable: "game");
        }

        using FogMap loaded = new();
        EngineFixture.Engine.ReadObjectImage(image, objectValue: loaded.Map, progress: null, classTable: "game");
        loaded.Map.ExplorationEnabled = false;
        Army loadedArmy = (loaded.Field(8, 8).GetArmyHexSprite()
            ?? throw new InvalidOperationException("The loaded field has no army.")).Army
            ?? throw new InvalidOperationException("The loaded sprite has no army.");
        loadedArmy.Status |= ArmyStatuses.Activated;
        loaded.SeatTheLocalHuman();
        loaded.Field(8, 8).SetExplored(PlayerId.Player2, value: false);

        loaded.Map.RebuildSeatedFog();

        Assert.False(loaded.Field(8, 8).GetExplored(PlayerId.Player2));
        Assert.True(loaded.Field(8, 8).FogCount > 0);
    }

    // PlayerStructure stores the radius. The walk calls ForgetRememberedUnfog through the seated
    // view. A method on the derived class does not replace the interface default unless the
    // implementing type declares it.
    [Fact]
    public void AStructureForgetThroughTheSeatedViewClearsTheRememberedRadius()
    {
        using FogProbeStructure structure = new();
        structure.Remember(6);
        ((ISeatedPlayerView)structure).ForgetRememberedUnfog();
        Assert.Equal(0, structure.UnfogRange);
    }

    // The fixture pack does not load UNITRES.PFS. A load looks a unit's resource up by index and drops
    // the unit when the index is missing. One resource stays in the list for the image round trip.
    private static HeldUnitResource HoldUnitResource()
    {
        UnitResourceList list = EngineFixture.Engine.GamePackOrNull?.UnitResources
            ?? throw new InvalidOperationException("The pack has no unit resources.");
        UnitResource resource = new(null) { Holder = EngineFixture.Engine };
        resource.SetOwner(list);
        return new HeldUnitResource(resource, release: () =>
        {
            _ = list.RemoveChild(resource);
            resource.Dispose();
        });
    }

    private sealed class HeldUnitResource(UnitResource resource, Action release) : IDisposable
    {
        internal UnitResource Resource { get; } = resource;

        private Action? _release = release;

        public void Dispose()
        {
            _release?.Invoke();
            _release = null;
        }
    }

    // The fixture pack does not load ABILITY.PFS. Vision's slot has to answer, or a visibility walk
    // throws. A level of 0 is the range a unit with no vision ability uses. The slot is put back afterwards.
    private static IDisposable HoldVisionAbility()
    {
        AbilityControl control = EngineFixture.Engine.GamePackOrNull?.AbilityControl
            ?? throw new InvalidOperationException("The pack has no ability control.");
        if (control[AbilityId.Vision] is not null)
        {
            return new VisionSlot(restore: static () => { });
        }

        int count = control.Abilities.Count;
        Ability vision = new(null, holder: EngineFixture.Engine, abilityId: AbilityId.Vision);
        while (control.Abilities.Count <= AbilityId.Vision.Value)
        {
            control.Abilities.Add(null);
        }

        control.Abilities[AbilityId.Vision.Value] = vision;
        return new VisionSlot(restore: () =>
        {
            if (control.Abilities.Count > AbilityId.Vision.Value && ReferenceEquals(control.Abilities[AbilityId.Vision.Value], vision))
            {
                control.Abilities[AbilityId.Vision.Value] = null;
            }

            while (control.Abilities.Count > count && control.Abilities[^1] is null)
            {
                control.Abilities.RemoveAt(control.Abilities.Count - 1);
            }

            vision.Dispose();
        });
    }

    private sealed class VisionSlot(Action restore) : IDisposable
    {
        private Action? _restore = restore;

        public void Dispose()
        {
            _restore?.Invoke();
            _restore = null;
        }
    }

    private sealed class FogProbeStructure : PlayerStructure
    {
        public FogProbeStructure()
            : base(null)
        {
        }

        public void Remember(byte radius) => UnfogRange = radius;
    }

    private sealed class FogMap : IDisposable
    {
        private readonly IDisposable _restore;

        internal StrategicMap Map { get; }

        internal FogMap()
        {
            Map = new StrategicMap(null, holder: EngineFixture.Engine) { Day = 4 };
            _restore = EngineFixture.UseMap(Map);
            Map.ExplorationEnabled = false;
            MapContainer container = new(Map) { Holder = EngineFixture.Engine };
            MapLevel level = new(container);
            level.CreateMapFieldList(width: 16, height: 16);
            container.Width = 16;
            container.Height = 16;
            container.LevelCount = 1;
            Map.MapContainer = container;
            IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);
            Player first = Map.Players.GetPlayers(1) ?? throw new InvalidOperationException("Player 1 is missing.");
            Player second = Map.Players.GetPlayers(2) ?? throw new InvalidOperationException("Player 2 is missing.");
            first.PlayerType = PlayerType.Cpu1;
            first.Status = PlayerStatus.Playing;
            second.PlayerType = PlayerType.Human;
            second.Status = PlayerStatus.Playing;
            LocalPlayerCommunicationControl communication = new(EngineFixture.Engine);
            communication.Setup(Map.Players.Count);
            for (int i = 0; i < Map.Players.Count; i++)
            {
                Player? seated = Map.Players.GetPlayers(i);
                communication.SetConnectionMode(
                    mode: seated?.PlayerType == PlayerType.Human ? ConnectionMode.Local : ConnectionMode.Global,
                    index: PlayerId.FromInt32(i));
            }

            _ = Map.PlayerCommunicator.ActivatePlayerCommunicationControl(communication);
            communication.Release();
            Map.Players.Update();
        }

        internal void PlacePlayer2Army(int x, int y, UnitResource resource)
        {
            ArmyHexSprite sprite = new(null) { Holder = EngineFixture.Engine };
            Army army = sprite.Army ?? throw new InvalidOperationException("The army is missing.");
            Unit unit = new(null)
            {
                Holder = EngineFixture.Engine,
                UnitId = 70,
                UnitResource = resource,
            };
            Assert.True(army.AddUnit(unit));
            // Set the player before Activated. An activated change runs formation and morale, which this fixture does not build.
            army.SetPlayer(PlayerId.Player2);
            army.Location = new MapCoordinate((sbyte)x, (sbyte)y, 0);
            army.Status |= ArmyStatuses.Activated;
            MapField field = Field(x, y);
            sprite.SetOwnerWithoutNotify(field);
            _ = field.AddHexSprite(sprite, hexNumber: 0);
        }

        internal void SeatTheLocalHuman()
        {
            Map.Players.Update();
            byte seated = Map.Players.LocalHumanPlayers[0];
            Assert.Equal(2, seated);
            Map.SeatedPlayer = PlayerId.FromOriginal((sbyte)seated);
        }

        internal MapField Field(int x, int y)
        {
            MapContainer container = Map.MapContainer ?? throw new InvalidOperationException("The map has no container.");
            return container.GetField(x, y, 0);
        }

        public void Dispose()
        {
            // Deactivate reads the map of the engine. Release this map before the fixture restores the previous one.
            try
            {
                Map.Dispose();
            }
            finally
            {
                _restore.Dispose();
            }
        }
    }
}
