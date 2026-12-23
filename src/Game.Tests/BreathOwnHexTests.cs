using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

/// <summary>
/// The attacker's own hex is not a breath target. Each path that can compute hex number 0 skips
/// that hex. A hex number above 60 is outside the direction table and is skipped the same way.
/// </summary>
[Collection("Engine")]
[EngineState]
[Trait("Issue", "564")]
public sealed class BreathOwnHexTests
{
    [Fact]
    public void EvalBreathOnTheAttackersHexDoesNotThrow()
    {
        using Arena arena = new();
        TacticalBattleUnit unit = arena.PlaceUnit(x: 2, y: 2);
        int value = 0;
        Exception? error = Record.Exception(() => arena.BattleAI.EvalBreath(ref value, ignore: null!, ability: AbilityId.FlameThrowing, spell: null, sourceX: 2, sourceY: 2, targetX: 2, targetY: 2, unit: unit));
        Assert.Null(error);
    }

    // Radius 5 starts at hex number 61 (HexGeometry.RadiusToHexNumberTable). Shipped breath reaches
    // 4 hexes, so this target is a longer reach than the shipped abilities give.
    [Fact]
    public void EvalBreathPastTheDirectionTableDoesNotThrow()
    {
        using Arena arena = new();
        TacticalBattleUnit unit = arena.PlaceUnit(x: 10, y: 10);
        int x = 0;
        int y = 0;
        HexGeometry.CenterHexNumberToHex(10, 10, hexNumber: 61, ref x, ref y);
        int value = 0;
        Exception? error = Record.Exception(() => arena.BattleAI.EvalBreath(ref value, ignore: null!, ability: AbilityId.FlameThrowing, spell: null, sourceX: 10, sourceY: 10, targetX: x, targetY: y, unit: unit));
        Assert.Null(error);
    }

    // EvalPath indexes SpellTypes for a casting spell. Spell id 10000 is past that table, so a
    // score that ran the path would throw. A failed aim returns 0 and leaves the value unchanged.
    [Fact]
    public void EvalBreathSkipsAFailedAimBeforeScoringThePath()
    {
        using Arena arena = new();
        TacticalBattleUnit unit = arena.PlaceUnit(x: 10, y: 10);
        int own = 40;
        int ownScore = arena.BattleAI.EvalBreath(ref own, ignore: null!, ability: AbilityId.SpellCasting, spell: SpellId.FromInt32(10_000), sourceX: 10, sourceY: 10, targetX: 10, targetY: 10, unit: unit);
        Assert.Equal(0, ownScore);
        Assert.Equal(40, own);
        int x = 0;
        int y = 0;
        HexGeometry.CenterHexNumberToHex(10, 10, hexNumber: 61, ref x, ref y);
        int past = 40;
        int pastScore = arena.BattleAI.EvalBreath(ref past, ignore: null!, ability: AbilityId.SpellCasting, spell: SpellId.FromInt32(10_000), sourceX: 10, sourceY: 10, targetX: x, targetY: y, unit: unit);
        Assert.Equal(0, pastScore);
        Assert.Equal(40, past);
    }

    [Fact]
    public void CalculateRangedPathOnTheUnitsHexDoesNotThrow()
    {
        using Arena arena = new();
        TacticalBattleUnitHexSprite sprite = arena.PlaceSprite(x: 2, y: 2);
        CombatUnitSelectionControl selection = new(new EngineObject(null) { Holder = EngineFixture.Engine });
        try
        {
            _ = selection.AddUnit(sprite);
            selection.SetCurrentMove(0);
            sprite.SelectedAbility = AbilityId.FlameThrowing.Value;
            Exception? error = Record.Exception(() => selection.CalculateRangedPath(x: 2, y: 2));
            Assert.Null(error);
        }
        finally
        {
            selection.Dispose();
        }
    }

    // AoWTC.pas:4890 draws the cone from the path end with BreathHN[hex number * 12 + i - 12].
    // A path that ends on the unit hex reads index -12.
    [Fact]
    public void RangedPathDrawOnTheUnitsHexDoesNotThrow()
    {
        using Arena arena = new();
        TacticalBattleUnitHexSprite sprite = arena.PlaceSprite(x: 2, y: 2);
        CombatUnitSelectionControl selection = new(new EngineObject(null) { Holder = EngineFixture.Engine });
        try
        {
            _ = selection.AddUnit(sprite);
            selection.SetCurrentMove(0);
            sprite.SelectedAbility = AbilityId.FlameThrowing.Value;
            HexGeometry.HexToPixel(2, 2, out int pixelX, out int pixelY);
            selection.RangedPath.Add(new Point3D { X = pixelX + 12, Y = pixelY + 12 });
            RangedPathHexSprite marker = selection.RangedPathHexSprite;
            marker.Selection = selection;
            marker.Range = 100;
            CustomImageLibrary targets = new(null);
            targets.Add(new QuietLibraryImage(targets));
            CustomImageLibrary marks = new(null);
            for (int i = 0; i < 5; i++)
            {
                marks.Add(new QuietLibraryImage(marks));
            }

            marker.SetImages(targets, miscellaneousImages: marks);
            Exception? error = Record.Exception(() => marker.Show(pixelXSurface: 0, pixelYSurface: 0, lockedSurface: default));
            Assert.Null(error);
        }
        finally
        {
            selection.Dispose();
        }
    }

    [Fact]
    public void NextStrikeOnTheUnitsHexDoesNotThrow()
    {
        using Arena arena = new();
        TacticalBattleUnit unit = arena.PlaceUnit(x: 2, y: 2);
        CombatAbilityRangedTokenEvent token = new(null) { Holder = EngineFixture.Engine };
        MemberNames.Field(typeof(CombatAbilityRangedTokenEvent), name: "_unit")!.SetValue(obj: token, value: unit);
        MemberNames.Field(typeof(CombatAbilityRangedTokenEvent), name: "_effectType")!.SetValue(obj: token, value: BattleEffectType.Breath);
        MemberNames.Field(typeof(CombatAbilityRangedTokenEvent), name: "_strikeCount")!.SetValue(obj: token, value: 20);
        MemberNames.Field(typeof(CombatAbilityRangedTokenEvent), name: "_strikeIndex")!.SetValue(obj: token, value: 0);
        token.TargetX = 2;
        token.TargetY = 2;
        Exception? error = Record.Exception(() => token.NextStrike());
        Assert.Null(error);
        // One failed aim advances the strike index once, from 0 to 1.
        int strikeIndex = (int)MemberNames.Field(typeof(CombatAbilityRangedTokenEvent), name: "_strikeIndex")!.GetValue(token)!;
        Assert.Equal(1, actual: strikeIndex);
    }

    private sealed class QuietLibraryImage(CustomImageLibrary? owner) : LibraryImage(owner)
    {
        public override void Show(int x, int y, in LockedSurface lockedSurface)
        {
            _ = x;
            _ = y;
            _ = lockedSurface;
        }
    }

    private sealed class Arena : IDisposable
    {
        private readonly IDisposable _packScope;
        private readonly IDisposable _combatScope;
        private readonly MapContainer _container;

        public Arena()
        {
            GamePack pack = EngineFixture.CreateGamePack(new ImageLibraryManager(null));
            _packScope = EngineFixture.UsePack(pack);
            pack.AbilityControl.RegisterAbility(new FlameThrowingAbility(null!, holder: EngineFixture.Engine));
            CombatMap map = new(null, holder: EngineFixture.Engine);
            _combatScope = EngineFixture.UseCombatMap(map);
            _container = new MapContainer(null) { Holder = EngineFixture.Engine };
            MapLevel level = new(_container);
            level.CreateMapFieldList(20, 20);
            _container.Map = map;
            map.MapContainer = _container;
            _container.Width = 20;
            _container.Height = 20;
            _container.LevelCount = 1;
            for (int x = 0; x < 20; x++)
            {
                for (int y = 0; y < 20; y++)
                {
                    MapField field = level.Field[x, y];
                    field.SetTerrain(TerrainType.FromOriginal((sbyte)TerrainType.Grass));
                    field.OverlayType = null;
                }
            }

            Combat = new TacticalBattle(null) { Holder = EngineFixture.Engine };
            CombatPlayer attacker = new(null!) { Holder = EngineFixture.Engine, SideIndex = 0 };
            CombatPlayer defender = new(null!) { Holder = EngineFixture.Engine, SideIndex = 1 };
            attacker.SetOwner(Combat.CombatData.Players);
            defender.SetOwner(Combat.CombatData.Players);
            map.SetCombat(Combat);
            EngineObject creator = new(null) { Holder = EngineFixture.Engine };
            BattleAI = new BattleAI(creator);
        }

        public TacticalBattle Combat { get; }

        public BattleAI BattleAI { get; }

        public TacticalBattleUnit PlaceUnit(int x, int y)
        {
            TacticalBattleUnitHexSprite sprite = PlaceSprite(x, y);
            return sprite.Unit;
        }

        public TacticalBattleUnitHexSprite PlaceSprite(int x, int y)
        {
            Troop troop = new(null) { Holder = EngineFixture.Engine };
            TacticalBattleUnit unit = new(null) { Holder = EngineFixture.Engine, Combat = Combat };
            unit.SetUnit(troop);
            unit.SetCombatPlayer(0);
            unit.MovePoints = unit.Moves;
            TacticalBattleUnitHexSprite sprite = new(null) { Holder = EngineFixture.Engine };
            sprite.Initialize(unit);
            MapField field = _container.MapLevels[0].Field[x, y];
            sprite.SetOwnerWithoutNotify(field);
            _ = field.AddHexSprite(sprite, hexNumber: 0);
            return sprite;
        }

        public void Dispose()
        {
            BattleAI.Dispose();
            _combatScope.Dispose();
            _packScope.Dispose();
        }
    }
}
