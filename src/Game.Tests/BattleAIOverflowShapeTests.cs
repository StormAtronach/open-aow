using System.Collections;
using System.Globalization;
using System.Reflection;
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Microsoft.Extensions.Logging;

namespace Aow.Game.Tests;

// Issue 496. Pass B has one case for each handler shape the rules procedures use.
// Pass C adds the ranged Execute delay, the one message-only site in the move and strike commands.
// Propagating sites let the exception leave. An overflow in a message-only handler skips the rest
// of its try and writes one warning. Any other exception in that handler calls MessageBox.
// A destination stored before the raise keeps the wrapped value.
// Pass D covers a stored frame, a blit coordinate, a cloud puff and the tactical map seed.
// Pass E covers the signed 16-bit adds of ActionFrame and the checked unsigned cursor-image add.
// The cursor frame and the ranged path frames stay ordinary increments.
[Collection("Engine")]
[EngineState]
public sealed class BattleAIOverflowShapeTests
{
    [Fact]
    public void DamageEvaluationOverflowLeavesTheMethod()
    {
        using EngineObject creator = new(null);
        using BattleAI battleAI = new(creator);
        using CombatObject source = new(null);
        using CombatObject target = new(null);
        using CombatObject anchor = new(null);
        target.AddTarget(anchor, combatValue: 0, wallCombatValue: 0, damageValue: 100_000_000);

        OverflowException exception = Assert.ThrowsAny<OverflowException>(() => battleAI.TacticalBattleDamageValueToDamageEvaluation(100, targetDamageValue: 0, source: source, target: target));

        Assert.Contains("tcDVtoDEV", actualString: exception.Message, comparisonType: StringComparison.Ordinal);
        Assert.Contains("mul", actualString: exception.Message, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void MakeTerrainPathWarnsAndSkipsWhenDamageEvaluationOverflows()
    {
        using Arena arena = new();
        TacticalBattleUnit mover = arena.PlaceMover(strength: 2_000_000, hitPoints: 100);
        int x = 0;
        int y = 0;
        HexGeometry.CenterHexNumberToHex(8, 8, hexNumber: 1, ref x, ref y);
        arena.PlaceEnemy(x, y, attack: 80, damage: 80);
        List<LoggedLine> warnings = [];
        using ILoggerFactory factory = LoggerFactory.Create(builder => builder.AddProvider(new WarningList(warnings)));
        using IDisposable loggerScope = RtlHost.IsolateLoggerFactory(factory);
        MovePath path = arena.Path((8, 8), (8, 10));
        int value = 5;

        int result = arena.BattleAI.MakeTerrainPath(arena.Settings, path: path, terrainValue: ref value, unit: mover, ignore: null, freeStrikes: true, findWalls: false, cost: 1);

        Assert.Equal(0, actual: value);
        Assert.Equal(0, actual: result);
        Assert.Contains(warnings, filter: line => line.Level == LogLevel.Warning && line.Text.Contains("tcDVtoDEV", comparisonType: StringComparison.Ordinal) && line.Text.Contains("mul", comparisonType: StringComparison.Ordinal));
    }

    [Fact]
    public void MakeTerrainPathStoresTheWrappedSubtractionAndSkipsTheRest()
    {
        using Arena arena = new();
        using ScriptedTroop probeTroop = new(attack: 80, damage: 80, hitPoints: 10) { Holder = EngineFixture.Engine };
        using TacticalBattleUnit probe = new(null) { Holder = EngineFixture.Engine, Combat = arena.Combat };
        probe.SetUnit(probeTroop);
        probe.SetCombatPlayer(1);
        TacticalBattleUnit sizing = arena.PlaceMover(strength: 1, hitPoints: 100);
        int damageValue = CombatObject.StrikeDamageValue(probe, target: sizing);
        Assert.InRange(damageValue, low: 1, high: 10_000);

        // The largest strength whose product with the damage value fits, so every tcDVtoDEV call returns.
        TacticalBattleUnit mover = arena.PlaceMover(strength: int.MaxValue / damageValue, hitPoints: 100);
        int term = mover.GetTargetStrength() * damageValue / 100 * 10;

        // Ten strikes fit and the eleventh overflows: the fifth enemy beside the second path point.
        Assert.InRange((long)term * 10, low: 1, high: 2_147_483_648L);
        Assert.True((long)term * 11 > 2_147_483_648L);
        (int X, int Y)[] centers = [(4, 4), (4, 10), (12, 4), (12, 10)];
        foreach ((int centerX, int centerY) in centers)
        {
            for (int hexNumber = 1; hexNumber <= 6; hexNumber++)
            {
                int neighborX = 0;
                int neighborY = 0;
                HexGeometry.CenterHexNumberToHex(centerX, centerY, hexNumber: hexNumber, ref neighborX, ref neighborY);
                arena.PlaceEnemy(neighborX, neighborY, attack: 80, damage: 80);
            }
        }

        List<LoggedLine> warnings = [];
        using ILoggerFactory factory = LoggerFactory.Create(builder => builder.AddProvider(new WarningList(warnings)));
        using IDisposable loggerScope = RtlHost.IsolateLoggerFactory(factory);
        MovePath path = arena.Path(centers);
        int value = 0;

        int result = arena.BattleAI.MakeTerrainPath(arena.Settings, path: path, terrainValue: ref value, unit: mover, ignore: null, freeStrikes: true, findWalls: false, cost: 1);

        // A skip leaves the wrapped eleventh subtraction and only the first point's move cost.
        // A continue goes on to 24 strikes and three move costs.
        Assert.Equal(unchecked((int)(-11L * term)), actual: value);
        Assert.Equal(3, actual: result);
        string expected = FormattableString.Invariant($"TCAI.MakeTerrainPath sub {-10 * term} {term}");
        Assert.Contains(warnings, filter: line => line.Level == LogLevel.Warning && line.Text == expected);
    }

    [Fact]
    public void DamageEvaluationSubtractionOverflowLeavesTheMethod()
    {
        using EngineObject creator = new(null);
        using BattleAI battleAI = new(creator);
        using CombatObject source = new(null);
        using CombatObject target = new(null);
        using CombatObject anchor = new(null);
        target.AddTarget(anchor, combatValue: 0, wallCombatValue: 0, damageValue: 1);
        source.AddTarget(anchor, combatValue: 0, wallCombatValue: 0, damageValue: 1);

        OverflowException exception = Assert.ThrowsAny<OverflowException>(() => battleAI.TacticalBattleDamageValueToDamageEvaluation(-2_000_000_000, targetDamageValue: 2_000_000_000, source: source, target: target));

        Assert.Equal("TCAI.tcDVtoDEV sub -2000000000 2000000000", actual: exception.Message);
    }

    [Fact]
    public void HeroStrengthDoublingOverflowLeavesTheMethod()
    {
        using Arena arena = new();
        using ScriptedHero hero = new(hitPoints: 10) { Holder = EngineFixture.Engine };
        TacticalBattleUnit target = arena.PlaceUnit(hero, strength: 1_500_000_000);
        using CombatObject source = new(null);

        OverflowException exception = Assert.ThrowsAny<OverflowException>(() => arena.BattleAI.TacticalBattleDamageValueToDamageEvaluation(1, targetDamageValue: 0, source: source, target: target));

        Assert.Equal("TCAI.tcDVtoDEV mul 1500000000 2", actual: exception.Message);
    }

    [Fact]
    public void UnitSafeStrengthOverflowLeavesTheMethod()
    {
        using Arena arena = new();
        using ScriptedHero hero = new(hitPoints: 10) { Holder = EngineFixture.Engine };
        TacticalBattleUnit unit = arena.PlaceUnit(hero, strength: 200_000_000);

        OverflowException exception = Assert.ThrowsAny<OverflowException>(() => arena.BattleAI.UnitSafe(unit, x: 0, y: 0));

        Assert.Equal("TCAI.UnitSafe mul 200000000 20", actual: exception.Message);
    }

    // The two CheckUnit sums that feed Abs reach the minimum value without an overflow. Delphi Abs
    // returns that value and the clamp below makes it 1.
    [Fact]
    public void AbsKeepsTheMinimumValueAsDelphiDoes()
    {
        Assert.Equal(int.MinValue, actual: TacticalArithmetic.Abs(int.MinValue));
        Assert.Equal(int.MaxValue, actual: TacticalArithmetic.Abs(-int.MaxValue));
        Assert.Equal(5, actual: TacticalArithmetic.Abs(-5));
        Assert.Equal(5, actual: TacticalArithmetic.Abs(5));
    }

    // The melee increment is the first of the eight FHeroMoves sites. The counter starts at the
    // maximum, so the add stores the wrapped value, the warning names CheckUnit, and the move is
    // not created.
    [Fact]
    public void HeroMoveIncrementOverflowSkipsTheMove()
    {
        using Arena arena = new();
        using StrategicMap strategicMap = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(strategicMap);
        using ScriptedTroop troop = new(attack: 10, damage: 10, hitPoints: 10) { Holder = EngineFixture.Engine };
        TacticalBattleUnit unit = arena.PlaceUnit(troop, strength: 1);
        unit.MovePoints = 30;
        arena.PlaceOnMap(unit, x: 8, y: 8);
        using ScriptedTroop enemyTroop = new(attack: 1, damage: 1, hitPoints: 10) { Holder = EngineFixture.Engine };
        TacticalBattleUnit enemy = arena.PlaceUnit(enemyTroop, strength: 1);
        enemy.SetCombatPlayer(1);

        int destinationX = 0;
        int destinationY = 0;
        HexGeometry.CenterHexNumberToHex(8, 8, hexNumber: 1, ref destinationX, ref destinationY);
        CombatMoveControlSettings settings = arena.Settings;
        settings.SetupMovePointData(width: 20, height: 20, levelCount: 1);
        settings.SetupLevel(0);
        settings.SetMovePoints(x: 8, y: 8, level: 0, value: 0);
        settings.SetMovePoints(x: destinationX, y: destinationY, level: 0, value: 3);
        settings.SetSourcePosition(x: 8, y: 8, level: 0);
        settings.Status = MoveControlSettingsStatus.Processed;
        SetHeroMoves(arena.BattleAI, value: int.MaxValue);

        List<LoggedLine> warnings = [];
        using ILoggerFactory factory = LoggerFactory.Create(builder => builder.AddProvider(new WarningList(warnings)));
        using IDisposable loggerScope = RtlHost.IsolateLoggerFactory(factory);
        DelphiList<CombatAbilityRef> abilities = [];

        arena.BattleAI.CheckUnit(destinationX, targetY: destinationY, hits: 10, hitPoints: 10, settings: settings, unit: unit, target: enemy, abilities: abilities, wall: null);

        Assert.Equal(int.MinValue, actual: HeroMoves(arena.BattleAI));
        Assert.Equal(0, actual: MoveCount(arena.BattleAI));
        Assert.Contains(warnings, filter: line => line.Level == LogLevel.Warning && line.Text == "TCAI.CheckUnit add 2147483647 1");
    }

    [Fact]
    public void RangedExecuteDelayOverflowWarnsAndStoresTheWrap()
    {
        using Arena arena = new();
        TacticalBattleUnit unit = arena.PlaceMover(strength: 1, hitPoints: 10);
        arena.PlaceOnMap(unit, x: 2, y: 2);
        CombatAbilityRangedTokenEvent token = new(null) { Holder = EngineFixture.Engine };
        SetField(token, name: "_state", value: 1);
        SetField(token, name: "_delay", value: int.MinValue);
        SetField(token, name: "_strikeCount", value: 1);
        SetField(token, name: "_strikeIndex", value: 0);
        SetField(token, name: "_effectType", value: BattleEffectType.Arrow);
        SetField(token, name: "_unit", value: unit);
        List<LoggedLine> warnings = [];
        using ILoggerFactory factory = LoggerFactory.Create(builder => builder.AddProvider(new WarningList(warnings)));
        using IDisposable loggerScope = RtlHost.IsolateLoggerFactory(factory);

        _ = token.Execute(null!);

        Assert.Contains(warnings, filter: line => line.Level == LogLevel.Warning && line.Text.Contains("TCAbRangedTE.Execute sub -2147483648 1", comparisonType: StringComparison.Ordinal));
        Assert.Equal(int.MaxValue, actual: Field<int>(token, name: "_delay"));
        Assert.Equal(0, actual: Field<int>(token, name: "_strikeIndex"));
    }

    // A null unit in state 1 throws inside the Token Execute try. That exception is not an overflow,
    // so the dialog host still receives the original text and caption. The delay overflow in the
    // same try writes the warning and does not open a dialog.
    [Fact]
    public void RangedExecuteOverflowWritesTheWarningAndANullUnitReachesTheDialog()
    {
        using Arena arena = new();
        RecordingDialogs dialogs = new();
        IDialogService? previous = RtlHost.Dialogs;
        RtlHost.Dialogs = dialogs;
        try
        {
            CombatAbilityRangedTokenEvent token = new(null) { Holder = EngineFixture.Engine, AbilityId = AbilityId.SpellCasting, SpellId = 4 };
            SetField(token, name: "_state", value: 1);
            SetField(token, name: "_strikeCount", value: 1);
            SetField(token, name: "_strikeIndex", value: 0);
            string caption = $"Error - TCRangedToken {AbilityIdExtensions.ToOriginal(token.AbilityId).ToString(CultureInfo.InvariantCulture)} {token.SpellId.ToString(CultureInfo.InvariantCulture)}";
            List<LoggedLine> warnings = [];
            using ILoggerFactory factory = LoggerFactory.Create(builder => builder.AddProvider(new WarningList(warnings)));
            using IDisposable loggerScope = RtlHost.IsolateLoggerFactory(factory);

            Assert.Equal(ExecuteResult.Done, token.Execute(null!));

            Assert.Contains(dialogs.Requests, filter: request => request.Text == "Error during Token Execute" && request.Caption == caption && request.Flags == 0);
            Assert.DoesNotContain(warnings, filter: line => line.Level == LogLevel.Warning && line.Text.Contains("Error during Token Execute", comparisonType: StringComparison.Ordinal));
            Assert.Contains(warnings, filter: line => line.Level == LogLevel.Error && line.Text.Contains("Error during Token Execute", comparisonType: StringComparison.Ordinal));

            CombatAbilityRangedTokenEvent overflow = new(null) { Holder = EngineFixture.Engine };
            TacticalBattleUnit unit = arena.PlaceMover(strength: 1, hitPoints: 10);
            arena.PlaceOnMap(unit, x: 2, y: 2);
            SetField(overflow, name: "_state", value: 1);
            SetField(overflow, name: "_delay", value: int.MinValue);
            SetField(overflow, name: "_strikeCount", value: 1);
            SetField(overflow, name: "_strikeIndex", value: 0);
            SetField(overflow, name: "_effectType", value: BattleEffectType.Arrow);
            SetField(overflow, name: "_unit", value: unit);
            int dialogCount = dialogs.Requests.Count;

            Assert.Equal(ExecuteResult.Retry, overflow.Execute(null!));

            Assert.Equal(dialogCount, actual: dialogs.Requests.Count);
            Assert.Contains(warnings, filter: line => line.Level == LogLevel.Warning && line.Text.Contains("TCAbRangedTE.Execute sub -2147483648 1", comparisonType: StringComparison.Ordinal));
            Assert.Equal(int.MaxValue, actual: Field<int>(overflow, name: "_delay"));
            Assert.Equal(0, actual: Field<int>(overflow, name: "_strikeIndex"));
        }
        finally
        {
            RtlHost.Dialogs = previous;
        }
    }

    // EffectType is None. With unchecked arithmetic the case sets Frame to -1 and Done to true.
    // After the fix the handler returns before the case, so Frame stays at the minimum value and Done stays false.
    [Fact]
    public void NewFrameOpeningAddOverflowWarnsAndSkipsTheCase()
    {
        using IDisposable combatScope = EngineFixture.UseCombatMap(null);
        using CombatMap combat = new(null, holder: EngineFixture.Engine);
        using BattleEffectSprite sprite = new(null) { Holder = EngineFixture.Engine, Cancelled = false, EffectType = BattleEffectType.None };
        SetMember(sprite, name: "Frame", value: int.MaxValue);
        List<LoggedLine> warnings = [];
        using IDisposable listener = Listen(warnings);

        sprite.NewFrame(null, e: EventArgs.Empty);

        Assert.Equal(int.MinValue, actual: sprite.Frame);
        Assert.False(sprite.Done);
        Assert.Contains(warnings, filter: line => line.Level == LogLevel.Warning && line.Text == "TfxHS.NewFrame add 2147483647 1");
    }

    // The entry frame survives the opening add of 1. AltArrow then adds 3 and Ray adds 12.
    // The wrapped frame is below every path length, so the case tail changes no Frame and no Done.
    // The fact pins the warning and the stored wrap.
    [Fact]
    public void NewFrameWiderAddsOverflowWarnsAndStoresTheWrap()
    {
        using IDisposable combatScope = EngineFixture.UseCombatMap(null);
        using CombatMap combat = new(null, holder: EngineFixture.Engine);
        using BattleEffectSprite altArrow = new(null) { Holder = EngineFixture.Engine, EffectType = BattleEffectType.AltArrow };
        SetMember(altArrow, name: "Frame", value: int.MaxValue - 1);
        using BattleEffectSprite ray = new(null) { Holder = EngineFixture.Engine, EffectType = BattleEffectType.Ray };
        SetMember(ray, name: "Frame", value: int.MaxValue - 11);
        List<LoggedLine> warnings = [];
        using IDisposable listener = Listen(warnings);

        altArrow.NewFrame(null, e: EventArgs.Empty);
        ray.NewFrame(null, e: EventArgs.Empty);

        Assert.Equal(unchecked(int.MaxValue + 3), actual: altArrow.Frame);
        Assert.False(altArrow.Done);
        Assert.Equal(unchecked(int.MaxValue + 2), actual: ray.Frame);
        Assert.False(ray.Done);
        Assert.Contains(warnings, filter: line => line.Level == LogLevel.Warning && line.Text == "TfxHS.NewFrame add 2147483647 3");
        Assert.Contains(warnings, filter: line => line.Level == LogLevel.Warning && line.Text == "TfxHS.NewFrame add 2147483637 12");
    }

    // OffsetX at the maximum and a path X one pixel past the surface. The add raises and the blit does not run.
    [Fact]
    public void ShowMovingLoopOffsetXOverflowSkipsTheBlit() => AssertMovingLoopOffset(offsetX: int.MaxValue, offsetY: 0);

    // The Y add is the same shape. It raises before the X add, and the blit does not run.
    [Fact]
    public void ShowMovingLoopOffsetYOverflowSkipsTheBlit() => AssertMovingLoopOffset(offsetX: 0, offsetY: int.MaxValue);

    // Path X at the maximum and a positive rounded cosine. The add raises before the puff stores X.
    [Fact]
    public void MakeCloudXOverflowSkipsThePuffStore()
    {
        RunMakeCloud(seed: 1, x: int.MaxValue, y: 0, assert: (sprite, combat, warnings) =>
        {
            Assert.Equal(int.MaxValue, actual: sprite.Path[0].X);
            Assert.Equal(0, actual: combat.Effects[0].Path[0].X);
            Assert.Contains(warnings, filter: line => line.Level == LogLevel.Warning && line.Text == "NewFrame.MakeCloud add 2147483647 1");
        });
    }

    // The Y term is divided by 2, so a positive rounding at radius 4 becomes 0. A negative term of 1
    // overflows when Y is the minimum value. The X store has already run.
    [Fact]
    public void MakeCloudYOverflowSkipsThePuffStore()
    {
        RunMakeCloud(seed: 18, x: 0, y: int.MinValue, assert: (sprite, combat, warnings) =>
        {
            Assert.Equal(int.MinValue, actual: sprite.Path[0].Y);
            Assert.Equal(1, actual: combat.Effects[0].Path[0].X);
            Assert.Equal(0, actual: combat.Effects[0].Path[0].Y);
            Assert.Contains(warnings, filter: line => line.Level == LogLevel.Warning && line.Text == "NewFrame.MakeCloud add -2147483648 -1");
        });
    }

    // A frame table of 8388608 entries at speed 255 wraps the unchecked product to the minimum value.
    // With unchecked arithmetic the subtract wraps to the maximum value and Frame >= that value is false at Frame 0, so the overflow changes no state.
    // The fact pins the warning only.
    [Fact]
    public void FinishSequenceOverflowWarnsAndLeavesTheEffectRunning()
    {
        using IDisposable combatScope = EngineFixture.UseCombatMap(null);
        using CombatMap combat = new(null, holder: EngineFixture.Engine);
        ImageSequence sequence = new(null) { SequenceMode = SequenceMode.FrameTable, SequenceSpeed = 255 };
        sequence.FrameTable.SetCount(8_388_608);
        SetMember(sequence, name: "ImageLibrary", value: new CustomImageLibrary(null));
        using ImageSequenceList list = new(null, imageLibrary: null);
        list.SetImageSequence(5, sequence: sequence);
        GamePack pack = EngineFixture.GamePack;
        FieldInfo sequences = MemberNames.Field(typeof(GamePack), name: "ImageSequences") ?? throw new MissingFieldException("ImageSequences");
        ImageSequenceList original = (ImageSequenceList)sequences.GetValue(pack)!;
        GamePack? previous = GamePack.Current;
        sequences.SetValue(obj: pack, value: list);
        GamePack.Current = pack;
        try
        {
            using BattleEffectSprite sprite = new(null) { Holder = EngineFixture.Engine, EffectType = BattleEffectType.WallSmoke };
            SetMember(sprite, name: "Frame", value: 0);
            List<LoggedLine> warnings = [];
            using IDisposable listener = Listen(warnings);

            sprite.Show(0, pixelYSurface: 0, lockedSurface: default);

            Assert.Equal(0, actual: sprite.Frame);
            Assert.False(sprite.Done);
            Assert.Contains(warnings, filter: line => line.Level == LogLevel.Warning && line.Text == "Show.FinishSequence sub -2147483648 1");
        }
        finally
        {
            sequences.SetValue(obj: pack, value: original);
            GamePack.Current = previous;
        }
    }

    // A seed at the maximum overflows the add of InitialRandomSeed. Y is 1 and X and L are 0, inside the loader range.
    // The add raises before RandSeed is stored, so the seed stays as it was.
    [Fact]
    public void RandomMapInitialRandomSeedAddLeavesTheSeed()
    {
        using StrategicMap map = new(null, holder: EngineFixture.Engine) { InitialRandomSeed = int.MaxValue };
        using IDisposable mapScope = EngineFixture.UseMap(map);
        using RandomBattleMapGenerator generator = new(EngineFixture.Engine);
        int seed = DelphiRandom.RandSeed;
        int combatX = CombatPlacement.CombatXLocation;
        int combatY = CombatPlacement.CombatYLocation;
        int combatL = CombatPlacement.CombatLLocation;
        Exception? caught = null;
        try
        {
            try
            {
                _ = generator.RandomMap(null, x: 0, y: 1, mapLevel: 0);
            }
            catch (Exception error)
            {
                caught = error;
            }

            Assert.Equal(seed, actual: DelphiRandom.RandSeed);
            OverflowException overflow = Assert.IsType<TacticalArithmeticOverflowException>(caught);
            Assert.Equal("TRndTacHsm.RandomMap add 128 2147483647", actual: overflow.Message);
        }
        finally
        {
            DelphiRandom.RandSeed = seed;
            CombatPlacement.CombatXLocation = combatX;
            CombatPlacement.CombatYLocation = combatY;
            CombatPlacement.CombatLLocation = combatL;
        }
    }

    // Busy takes the arm PY - Y - 8 and leaves the OffsetY add unevaluated.
    // OffsetY is the maximum value, so the other arm overflows, and the shadow still draws.
    [Fact]
    public void ShowShadowBusySkipsTheOffsetAddAndDraws()
    {
        GameEngine engine = EngineFixture.Engine;
        StrategicMap map = new(null, holder: engine);
        MapField field = new(null) { Holder = engine };
        TacticalBattleUnitHexSprite sprite = new(field) { Holder = engine, Busy = true, OffsetY = int.MaxValue };
        UnitGraphicsResource resource = new(null) { Holder = engine };
        try
        {
            sprite.UnitGraphicsResource = resource;
            CountedImage image = new();
            ImageSequence sequence = new(null) { SequenceMode = SequenceMode.None };
            CustomImageLibrary library = new(null) { Count = 1 };
            CustomImageLibrary.ImageItem[] images = [new() { Image = image, Reference = -1 }];
            SetMember(library, name: "Images", value: images);
            SetMember(sequence, name: "ImageLibrary", value: library);
            resource.Sequences.SetImageSequence(sprite.Direction + 23, sequence: sequence);
            using IDisposable mapScope = EngineFixture.UseMap(map);

            sprite.ShowShadow(0, Y: -9, lockedSurface: default);

            Assert.Equal(1, actual: image.Shows);
        }
        finally
        {
            StrategicMap? previous = engine.StrategicMap;
            StrategicMap destroying = new(null, holder: engine) { Status = HexSpriteMapStatuses.Destroying };
            EngineFixture.SetMap(destroying);
            SetMember(sprite, name: "Abilities", value: new List<CombatAbilityRef>());
            sprite.SetOwner(null);
            sprite.Dispose();
            resource.Dispose();
            field.Dispose();
            map.Dispose();
            EngineFixture.SetMap(previous);
            destroying.Dispose();
        }
    }

    // Hex (0, 0) is pixel 8. Show at surface x -1 checks the add of 9 and the maximum offset.
    // The warning names that add, and the call returns (deviations.md section 130).
    [Fact]
    public void ShowOffsetOverflowWarnsAndReturns()
    {
        GameEngine engine = EngineFixture.Engine;
        StrategicMap map = new(null, holder: engine);
        MapField field = new(null) { Holder = engine, HexX = 0, HexY = 0 };
        TacticalBattleUnitHexSprite sprite = new(field) { Holder = engine, OffsetX = int.MaxValue };
        UnitGraphicsResource resource = new(null) { Holder = engine };
        try
        {
            sprite.UnitGraphicsResource = resource;
            ImageSequence sequence = new(null) { SequenceMode = SequenceMode.None };
            resource.Sequences.SetImageSequence(sprite.Direction + 23, sequence: sequence);
            using IDisposable mapScope = EngineFixture.UseMap(map);
            List<LoggedLine> warnings = [];
            using IDisposable listener = Listen(warnings);

            sprite.Show(-1, pixelYSurface: 0, lockedSurface: default);

            Assert.Contains(warnings, filter: line => line.Level == LogLevel.Warning && line.Text == "TTacticalCombatUnitHS.Show add 9 2147483647");
        }
        finally
        {
            StrategicMap? previous = engine.StrategicMap;
            StrategicMap destroying = new(null, holder: engine) { Status = HexSpriteMapStatuses.Destroying };
            EngineFixture.SetMap(destroying);
            SetMember(sprite, name: "Abilities", value: new List<CombatAbilityRef>());
            sprite.SetOwner(null);
            sprite.Dispose();
            resource.Dispose();
            field.Dispose();
            map.Dispose();
            EngineFixture.SetMap(previous);
            destroying.Dispose();
        }
    }

    // 00421aa1. With unchecked arithmetic the word add stores -32768 and NewFrame returns.
    // The sequence end is 32768, so the wrapped frame does not set ActionDone.
    [Fact]
    public void MeleeActionFrameAddOverflowStoresTheWrapAndLeaves()
        => AssertActionFrameSignedAdd(action: TacticalBattleUnitHexSprite.SpriteAction.MeleeHit, sequenceIndex: 14, useGamePack: false);

    // 00421b46. The add runs only while the frame is below the sequence end. 32767 is still below 32768.
    [Fact]
    public void BreathActionFrameAddOverflowStoresTheWrapAndLeaves()
        => AssertActionFrameSignedAdd(action: TacticalBattleUnitHexSprite.SpriteAction.BreathAttack, sequenceIndex: 14, useGamePack: false);

    // 00421b93. Hit uses the sequence at Direction + 17.
    [Fact]
    public void HitActionFrameAddOverflowStoresTheWrapAndLeaves()
        => AssertActionFrameSignedAdd(action: TacticalBattleUnitHexSprite.SpriteAction.Hit, sequenceIndex: 20, useGamePack: false);

    // 00421c1b. Round attack reads the pack sequence at Direction + 16.
    [Fact]
    public void RoundActionFrameAddOverflowStoresTheWrapAndLeaves()
        => AssertActionFrameSignedAdd(action: TacticalBattleUnitHexSprite.SpriteAction.RoundAttack, sequenceIndex: 19, useGamePack: true);

    // 0041f828. FCursorImage is the Word at +0x2c. The add writes that word and jae raises at 65535.
    [Fact]
    public void CursorImageAddOverflowStoresTheWrapAndLeaves()
    {
        using IDisposable combatScope = EngineFixture.UseCombatMap(null);
        CombatMap map = new(null, holder: EngineFixture.Engine);
        EngineFixture.SetCombatMap(map);
        SetMember(map, name: "_rememberedEngine", value: EngineFixture.Engine);
        MapContainer container = new(null) { Holder = EngineFixture.Engine };
        MapLevel level = new(container);
        level.CreateMapFieldList(5, 5);
        container.Map = map;
        map.MapContainer = container;
        container.Width = 5;
        container.Height = 5;
        container.LevelCount = 1;
        Troop troop = new(null) { Holder = EngineFixture.Engine };
        TacticalBattleUnit unit = new(null) { Holder = EngineFixture.Engine, MovePoints = 40 };
        unit.SetUnit(troop);
        TacticalBattleUnitHexSprite sprite = new(null) { Holder = EngineFixture.Engine };
        sprite.Initialize(unit);
        CombatUnitSelectionControl control = map.UnitSelection;
        try
        {
            _ = control.AddUnit(sprite);
            control.SetCurrentMove(0);
            sprite.SelectedAbility = 30_000;
            map.ExplorationEnabled = false;
            _ = map.SetViewPort(pixelX: 0, pixelY: 0, mapLevel: 0, width: 160, height: 160);
            HexGeometry.HexToPixel(2, 2, out int pixelX, out int pixelY);
            SetMember(map.Mouse, name: "X", value: pixelX - map.ViewPixelX);
            SetMember(map.Mouse, name: "Y", value: pixelY - map.ViewPixelY);
            SetMember(control, name: "_cursorFrame", value: 4);
            SetMember(control, name: "_cursorImage", value: 65_535);
            Exception? caught = null;
            try
            {
                control.UpdateMoveCursor();
            }
            catch (Exception error)
            {
                caught = error;
            }

            int image = (int)MemberNames.Field(typeof(CombatUnitSelectionControl), name: "_cursorImage")!.GetValue(control)!;
            Assert.Equal(0, actual: image);
            OverflowException overflow = Assert.IsType<TacticalArithmeticOverflowException>(caught);
            Assert.Equal("TCombatUnitSelectionControl.UpdateMoveCursor add 65535 1", actual: overflow.Message);
        }
        finally
        {
            SetMember(sprite, name: "Abilities", value: new List<CombatAbilityRef>());
            sprite.Dispose();
            unit.Dispose();
            map.SetOwner(null);
            map.Dispose();
        }
    }

    private static void AssertActionFrameSignedAdd(TacticalBattleUnitHexSprite.SpriteAction action, int sequenceIndex, bool useGamePack)
    {
        using IDisposable combatScope = EngineFixture.UseCombatMap(null);
        using CombatMap combat = new(null, holder: EngineFixture.Engine);
        combat.PlaySounds = false;
        ImageSequence sequence = new(null) { SequenceMode = SequenceMode.FrameTable };
        sequence.FrameTable.SetCount(32_769);
        UnitGraphicsResource resource = new(null) { Holder = EngineFixture.Engine };
        TacticalBattleUnitHexSprite sprite = new(null) { Holder = EngineFixture.Engine, Direction = 3 };
        GamePack pack = EngineFixture.GamePack;
        FieldInfo sequences = MemberNames.Field(typeof(GamePack), name: "ImageSequences") ?? throw new MissingFieldException("ImageSequences");
        ImageSequenceList? originalSequences = useGamePack ? (ImageSequenceList)sequences.GetValue(pack)! : null;
        ImageSequenceList? packList = useGamePack ? new ImageSequenceList(null, imageLibrary: null) : null;
        GamePack? previousPack = GamePack.Current;
        try
        {
            sprite.UnitGraphicsResource = resource;
            if (useGamePack)
            {
                packList!.SetImageSequence(sequenceIndex, sequence: sequence);
                sequences.SetValue(obj: pack, value: packList);
                GamePack.Current = pack;
            }
            else
            {
                resource.Sequences.SetImageSequence(sequenceIndex, sequence: sequence);
            }

            sprite.SetAction(action);
            SetMember(sprite, name: "ActionFrame", value: 32_767);
            Exception? caught = null;
            try
            {
                sprite.NewFrame(null, e: EventArgs.Empty);
            }
            catch (Exception error)
            {
                caught = error;
            }

            Assert.Equal(-32_768, actual: sprite.ActionFrame);
            Assert.False(sprite.ActionDone);
            OverflowException overflow = Assert.IsType<TacticalArithmeticOverflowException>(caught);
            Assert.Equal("TTacticalCombatUnitHS.NewFrame add 32767 1", actual: overflow.Message);
        }
        finally
        {
            if (useGamePack)
            {
                sequences.SetValue(obj: pack, value: originalSequences);
                GamePack.Current = previousPack;
                packList?.Dispose();
            }

            SetMember(sprite, name: "Abilities", value: new List<CombatAbilityRef>());
            sprite.Dispose();
            resource.Dispose();
        }
    }

    private static void AssertMovingLoopOffset(int offsetX, int offsetY)
    {
        using StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        CountedImage image = new();
        using ImageSequence sequence = new(null) { SequenceMode = SequenceMode.None, OffsetX = offsetX, OffsetY = offsetY };
        CustomImageLibrary library = new(null) { Count = 1 };
        CustomImageLibrary.ImageItem[] images = [new() { Image = image, Reference = -1 }];
        SetMember(library, name: "Images", value: images);
        SetMember(sequence, name: "ImageLibrary", value: library);
        using IDisposable combatScope = EngineFixture.UseCombatMap(null);
        using CombatMap combat = new(null, holder: EngineFixture.Engine);
        using BattleEffectSprite sprite = new(null) { Holder = EngineFixture.Engine, EffectType = BattleEffectType.Arrow };
        SetMember(sprite, name: "Frame", value: 0);
        sprite.Path.Add(new Point3D { X = 1, Y = 1, Z = 0 });
        List<LoggedLine> warnings = [];
        using IDisposable listener = Listen(warnings);

        ShowThroughAbility(sprite, sequence, show: () => sprite.Show(0, pixelYSurface: 0, lockedSurface: default));

        Assert.Equal(0, actual: image.Shows);
        Assert.False(sprite.Done);
        Assert.Contains(warnings, filter: line => line.Level == LogLevel.Warning && line.Text == "Show.ShowMovingLoop add 1 2147483647");
    }

    private static void ShowThroughAbility(BattleEffectSprite sprite, ImageSequence sequence, Action show)
    {
        GamePack pack = EngineFixture.GamePack;
        GamePack? previous = GamePack.Current;
        GamePack.Current = pack;
        int id = pack.AbilityControl.GetCount();
        Ability ability = new(null, holder: EngineFixture.Engine, abilityId: AbilityId.FromInt32(id));
        bool registered = false;
        try
        {
            pack.AbilityControl.RegisterAbility(ability);
            registered = true;
            ImageSequence owned = new(ability.ImageSequences)
            {
                SequenceMode = sequence.SequenceMode,
                OffsetX = sequence.OffsetX,
                OffsetY = sequence.OffsetY,
                ImageIndex = sequence.ImageIndex,
            };
            SetMember(owned, name: "ImageLibrary", value: sequence.ImageLibrary);
            ability.ImageSequences.SetImageSequence(0, sequence: owned);
            sprite.AbilityIndex = ability.AbilityId;
            sprite.Variant = 0;
            show();
        }
        finally
        {
            GamePack.Current = previous;
            if (registered)
            {
                pack.AbilityControl.UnregisterAbility(ability);
                if (pack.AbilityControl.GetCount() == id + 1)
                {
                    pack.AbilityControl.Abilities.RemoveAt(id);
                }
            }
            else
            {
                ability.Dispose();
            }
        }
    }

    private static void RunMakeCloud(int seed, int x, int y, Action<BattleEffectSprite, CombatMap, List<LoggedLine>> assert)
    {
        using IDisposable combatScope = EngineFixture.UseCombatMap(null);
        using CombatMap combat = new(null, holder: EngineFixture.Engine);
        int presentationSeed = PresentationRandom.GetSeed(emulate: false);
        int delphiSeed = DelphiRandom.RandSeed;
        PresentationRandom.SetSeed(seed, emulate: false);
        DelphiRandom.RandSeed = seed;
        try
        {
            using BattleEffectSprite sprite = new(null) { Holder = EngineFixture.Engine, EffectType = BattleEffectType.Cloud };
            SetMember(sprite, name: "Frame", value: 3);
            sprite.Path.Add(new Point3D { X = x, Y = y, Z = 0 });
            List<LoggedLine> warnings = [];
            using IDisposable listener = Listen(warnings);

            sprite.NewFrame(null, e: EventArgs.Empty);

            Assert.Equal(4, actual: sprite.Frame);
            Assert.False(sprite.Done);
            _ = Assert.Single(combat.Effects);
            assert(sprite, combat, warnings);
        }
        finally
        {
            PresentationRandom.SetSeed(presentationSeed, emulate: false);
            DelphiRandom.RandSeed = delphiSeed;
        }
    }

    private static IDisposable Listen(List<LoggedLine> warnings)
    {
        ILoggerFactory factory = LoggerFactory.Create(builder => builder.AddProvider(new WarningList(warnings)));
        return new Listening(factory, scope: RtlHost.IsolateLoggerFactory(factory));
    }

    private static void SetMember(object target, string name, object? value)
        => (MemberNames.Field(target.GetType(), name) ?? throw new MissingFieldException(name)).SetValue(obj: target, value: value);

    private static FieldInfo RequireField(Type type, string name)
    {
        FieldInfo? field = type.GetField(name, bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.True(field is not null, userMessage: name);
        return field;
    }

    private static void SetField(object target, string name, object value)
        => RequireField(target.GetType(), name).SetValue(obj: target, value: value);

    private static T Field<T>(object target, string name)
        => (T)RequireField(target.GetType(), name).GetValue(target)!;

    private static void SetHeroMoves(BattleAI battleAI, int value)
        => RequireField(typeof(BattleAI), name: "_heroMoves").SetValue(obj: battleAI, value: value);

    private static int HeroMoves(BattleAI battleAI)
        => (int)RequireField(typeof(BattleAI), name: "_heroMoves").GetValue(battleAI)!;

    private static int MoveCount(BattleAI battleAI)
    {
        object moves = RequireField(typeof(BattleAI), name: "_moves").GetValue(battleAI)!;
        return ((IList)moves).Count;
    }

    private sealed class RecordingDialogs : IDialogService
    {
        public List<DialogRequest> Requests { get; } = [];

        public int Show(DialogRequest request)
        {
            Requests.Add(request);
            return request.DefaultResult;
        }
    }

    private sealed class ScriptedTroop(int attack, int damage, int hitPoints) : Troop(null)
    {
        public override int GetAttack() => attack;

        public override int GetDamage() => damage;

        public override int GetDefense() => 0;

        public override int GetResistance() => 0;

        public override int GetHitPoints() => hitPoints;

        public override int GetHits() => hitPoints > 0 ? hitPoints : 1;

        public override DamageTypes GetImmunityTypes() => DamageTypes.None;

        public override DamageTypes GetProtectionTypes() => DamageTypes.None;

        public override bool GetAbilityEnabled(AbilityId abilityId) => abilityId == AbilityId.Strike;
    }

    private sealed class ScriptedHero(int hitPoints) : Hero(null)
    {
        public override int GetHitPoints() => hitPoints;

        public override int GetHits() => hitPoints;

        public override bool GetAbilityEnabled(AbilityId abilityId) => false;
    }

    private sealed class Arena : IDisposable
    {
        private readonly IDisposable _packScope;
        private readonly IDisposable _combatScope;
        private readonly MapContainer _container;

        public Arena()
        {
            GamePack pack = EngineFixture.CreateGamePack(new ImageLibraryManager(null));
            pack.AbilityControl.RegisterAbility(new StrikeAbility(null, holder: EngineFixture.Engine));
            _packScope = EngineFixture.UsePack(pack);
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
            MovePointTable table = default;
            table.Fill(3);
            Settings = new CombatMoveControlSettings(null!) { Holder = EngineFixture.Engine, MovePointTable = table };
        }

        public TacticalBattle Combat { get; }

        public BattleAI BattleAI { get; }

        public CombatMoveControlSettings Settings { get; }

        public TacticalBattleUnit PlaceMover(int strength, int hitPoints)
            => PlaceUnit(new ScriptedTroop(attack: 1, damage: 1, hitPoints: hitPoints) { Holder = EngineFixture.Engine }, strength);

        public TacticalBattleUnit PlaceUnit(Troop troop, int strength)
        {
            TacticalBattleUnit unit = new(null) { Holder = EngineFixture.Engine, Combat = Combat };
            unit.SetUnit(troop);
            unit.SetCombatPlayer(0);
            CombatObject anchor = new(null) { Holder = EngineFixture.Engine };
            unit.AddTarget(anchor, combatValue: 0, wallCombatValue: 0, damageValue: strength);
            return unit;
        }

        public void PlaceOnMap(TacticalBattleUnit unit, int x, int y)
        {
            TacticalBattleUnitHexSprite sprite = new(null) { Holder = EngineFixture.Engine };
            sprite.Initialize(unit);
            MapField field = _container.MapLevels[0].Field[x, y];
            sprite.SetOwnerWithoutNotify(field);
            _ = field.AddHexSprite(sprite, hexNumber: 0);
        }

        public void PlaceEnemy(int x, int y, int attack, int damage)
        {
            ScriptedTroop troop = new(attack: attack, damage: damage, hitPoints: 10) { Holder = EngineFixture.Engine };
            TacticalBattleUnit enemy = new(null) { Holder = EngineFixture.Engine, Combat = Combat };
            enemy.SetUnit(troop);
            enemy.SetCombatPlayer(1);
            TacticalBattleUnitHexSprite sprite = new(null) { Holder = EngineFixture.Engine };
            sprite.Initialize(enemy);
            MapField field = _container.MapLevels[0].Field[x, y];
            sprite.SetOwnerWithoutNotify(field);
            _ = field.AddHexSprite(sprite, hexNumber: 0);
        }

        public MovePath Path(params (int X, int Y)[] points)
        {
            MovePath path = [];
            foreach ((int x, int y) in points)
            {
                _ = path.Add(new PathStep(new MapCoordinate((sbyte)x, (sbyte)y, 0), MoveCost: 0));
            }

            return path;
        }

        public void Dispose()
        {
            BattleAI.Dispose();
            _combatScope.Dispose();
            _packScope.Dispose();
        }
    }

    private sealed class CountedImage() : LibraryImage(null!)
    {
        public int Shows { get; private set; }

        public override void Show(int x, int y, in LockedSurface surface) => Shows += 1;
    }

    private sealed class Listening(ILoggerFactory factory, IDisposable scope) : IDisposable
    {
        public void Dispose()
        {
            scope.Dispose();
            factory.Dispose();
        }
    }

    private sealed record LoggedLine(LogLevel Level, string Text);

    private sealed class WarningList(List<LoggedLine> lines) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new Logger(lines);

        public void Dispose()
        {
        }

        private sealed class Logger(List<LoggedLine> lines) : ILogger
        {
            public IDisposable BeginScope<TState>(TState state)
                where TState : notnull
                => Empty.Instance;

            public bool IsEnabled(LogLevel logLevel) => logLevel is LogLevel.Warning or LogLevel.Error or LogLevel.Debug;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (logLevel is LogLevel.Warning or LogLevel.Error or LogLevel.Debug)
                {
                    lines.Add(new LoggedLine(logLevel, Text: formatter(state, exception)));
                }
            }

            private sealed class Empty : IDisposable
            {
                public static Empty Instance { get; } = new();

                public void Dispose()
                {
                }
            }
        }
    }
}
