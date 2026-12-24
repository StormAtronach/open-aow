// Translated from AoWE.pas.
using System.Diagnostics;
using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Game.World.Terrain;
using Aow.Rtl;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiAssert;
using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.Combat;

// AllUnits. ActiveUnits. Sides. Result. Superiority. Efficiency. Wall. Round.
// NextCpuId. Invalid. Work
public sealed class CombatPredictor : IDisposable
{
    // CombatPredictor.pas:292
    public CombatPredictor(EngineObject creator)
    {
        Creator = creator;
        _allUnits = [];
        _activeUnits = [];
        CombatPredictorSide attackingSide = [];
        Sides[0] = attackingSide;
        CombatPredictorSide defendingSide = [];
        Sides[1] = defendingSide;
    }

    // The node that created this predictor. It and the nodes it creates reach the engine through it.
    public EngineObject Creator { get; }

    // Every slot below the count of these lists and of the sides holds a unit, see CombatPredictorUnitList.
    private readonly CombatPredictorUnitList _allUnits;
    private readonly CombatPredictorUnitList _activeUnits;

    public CombatPredictorSide[] Sides { get; } = new CombatPredictorSide[2];

    public int Result { get; private set; }

    private int _superiority;
    private int _efficiency;
    private CombatPredictorUnit? _wall;
    private int _round;
    private int _nextCpuId;

    public int Invalid { get; set; }
    public int Work { get; set; }

    // CombatPredictor.pas:301
    public void Dispose()
    {
        Reset();
        Sides[0].Dispose();
        Sides[1].Dispose();
    }

    // CombatPredictor.pas:311
    public void Reset()
    {
        for (int i = _allUnits.Count - 1; i >= 0; i--)
        {
            (_allUnits.List[i] as IDisposable)?.Dispose();
        }

        _wall = null;
        _allUnits.Count = 0;
        _activeUnits.Count = 0;
        Sides[0].Count = 0;
        Sides[1].Count = 0;
        _superiority = -1;
        _efficiency = -1;
        _nextCpuId = 0;
    }

    // CombatPredictor.pas:325
    public int CreateUniqueCpuId()
    {
        int result = _nextCpuId;
        _nextCpuId += 1;
        return result;
    }

    // CombatPredictor.pas:328
    public void EnableAllUnits()
    {
        PruneDepartedUnits();
        for (int i = _allUnits.Count - 1; i >= 0; i--)
        {
            if (_allUnits.List[i]!.Enabled == 0)
            {
                _allUnits.List[i]!.Enabled = 1;
                Invalid = 1;
            }
        }
    }

    // CombatPredictor.pas:339
    public void Validate()
    {
        if (Invalid != 0)
        {
            _ = Execute();
        }
    }

    // CombatPredictor.pas:342
    public void ResetCombat()
    {
        PruneDepartedUnits();
        Invalid = 1;
        _superiority = -1;
        _efficiency = -1;
        _round = 0;
        for (int i = _allUnits.Count - 1; i >= 0; i--)
        {
            _allUnits.List[i]!.ResetCombat();
        }
    }

    // CombatPredictor.pas:352
    public void SetupCombat(int wallPhase)
    {
        PruneDepartedUnits();
        _activeUnits.Clear();
        if (Sides[0].UnitsChangedFlags[0] != 0)
        {
            for (int i = Sides[1].Count - 1; i >= 0; i--)
            {
                Sides[1].List[i]!.InvalidateTargets();
            }

            Sides[0].UnitsChangedFlags[0] = 0;
        }

        if (Sides[1].UnitsChangedFlags[0] != 0)
        {
            for (int i = Sides[0].Count - 1; i >= 0; i--)
            {
                Sides[0].List[i]!.InvalidateTargets();
            }

            Sides[1].UnitsChangedFlags[0] = 0;
        }

        for (int i = _allUnits.Count - 1; i >= 0; i--)
        {
            _allUnits.List[i]!.ResetRoundTargets();
        }

        for (int i = _allUnits.Count - 1; i >= 0; i--)
        {
            _allUnits.List[i]!.SetupRoundTargets(wallPhase.TruncateToByte());
        }

        for (int i = _allUnits.Count - 1; i >= 0; i--)
        {
            _allUnits.List[i]!.UpdateRoundTargetPriority();
        }

        for (int i = _allUnits.Count - 1; i >= 0; i--)
        {
            CombatPredictorUnit unit = _allUnits.List[i]!;
            if (unit.Enabled != 0 && unit.RoundTargets.Count != 0)
            {
                unit.SortRoundTargets();
                _ = _activeUnits.Add(unit);
            }
        }
    }

    // CombatPredictor.pas:380
    public bool ExecuteCombatRound()
    {
        PruneDepartedUnits();
        CombatPredictorUnit unit;
        bool result = false;
        for (int i = _activeUnits.Count - 1; i >= 0; i--)
        {
            unit = _activeUnits.List[i]!;
            if (!unit.ExecuteRound())
            {
                _activeUnits.Delete(i);
            }
            else
            {
                result = true;
            }
        }

        for (int i = _activeUnits.Count - 1; i >= 0; i--)
        {
            unit = _activeUnits.List[i]!;
            if (unit.HitPoints <= 0)
            {
                _activeUnits.Delete(i);
            }
        }

        if (result)
        {
            _round += 1;
        }

        return result;
    }

    // The terrain of the wall's city hex (issue 409). It decides which troops cross the wall.
    public int WallTerrain { get; internal set; } = (int)TerrainType.Grass;

    // CombatPredictor.pas:398
    public bool CanPassWall()
    {
        PruneDepartedUnits();
        try
        {
            int terrain = WallTerrain;
            return _allUnits.FindLastIndex(unit =>
            {
                if (unit!.Troop is { IsDisposed: true })
                {
                    Debug.Assert(false, message: "CombatPredictor timing gate broke: cached troop was disposed before CanPassWall.");
                    return false;
                }

                // Issue 409 (docs/specs/deviations.md section 8): the original asks every troop in the
                // list for wall passing, a defender and a troop the wall phase killed among them. The port
                // counts a living attacker that crosses the city's wall in a tactical battle, on the city
                // hex's terrain, which the battle map copies. The gate's emulation keeps the original's
                // reading (CombatPredictor.pas:398-412).
                return GateSwitches.EmulateOriginalBugs
                    ? unit.Troop is { IsRetired: false } && unit.Troop.GetWallCombatFeatures().Contains(WallCombatFeatures.WallPassing)
                    : unit.Side == 0
                        && unit.HitPoints > 0
                        && unit.Troop is { IsRetired: false }
                        && CityWall.CanCross(unit.Troop, terrainNumber: terrain);
            }) != -1;
        }
        catch
        {
            return false;
        }
    }

    // CombatPredictor.pas:415
    public void FinishCombat()
    {
        PruneDepartedUnits();
        Span<int> surviving = stackalloc int[2];
        Span<int> hits = stackalloc int[2];
        for (int i = _allUnits.Count - 1; i >= 0; i--)
        {
            CombatPredictorUnit unit = _allUnits.List[i]!;
            unit.FinishCombat();
            if (!unit.Status.Contains(CombatPredictorUnitStatuses.Destroyed))
            {
                surviving[unit.Side] += 1;
            }

            hits[unit.Side] += unit.HitPoints;
        }

        if (surviving[1] == 0 && surviving[0] == 0)
        {
            Result = hits[0] >= hits[1] ? 3 : 4;
        }
        else
        {
            if (surviving[1] == 0)
            {
                Result = 3;
            }
            else
            {
                CombatPredictorUnit? wall = _wall;
                Result = wall is not null && wall.HitPoints > 0
                    ? surviving[1] == 1 && CanPassWall() ? 3 : 8
                    : surviving[0] == 0 ? 4 : 2;
            }
        }

        _activeUnits.Clear();
    }

    // CombatPredictor.pas:440
    public CombatResult Execute()
    {
        PruneDepartedUnits();
        if (_wall is not null)
        {
            ResetCombat();
            SetupCombat(1);
            while (_wall.HitPoints > 0 && ExecuteCombatRound())
            {
            }

            if (_wall.HitPoints <= 0)
            {
                SetupCombat(0);
                while (ExecuteCombatRound())
                {
                }
            }

            FinishCombat();
        }
        else
        {
            ResetCombat();
            SetupCombat(0);
            while (ExecuteCombatRound())
            {
            }

            FinishCombat();
        }

        int work = Work;
        if (!GateSwitches.EmulateOriginalBugs)
        {
            // deviations.md section 94. Each charge starts a new work interval.
            Work = 0;
        }

        Creator.GetEngine().StrategicMap.AIExecutor.UseProcessTime(work * 58);
        CombatResult result = (CombatResult)Result;
        Invalid = 0;
        return result;
    }

    // CombatPredictor.pas:466
    public void DeleteUnit(Troop troop)
    {
        int unitIndex = _allUnits.IndexOfUnit(troop);
        if (unitIndex != -1)
        {
            CombatPredictorUnit unit = _allUnits.GetUnits(unitIndex);
            int sideUnitIndex = Sides[unit.Side].IndexOfUnit(troop);
            if (sideUnitIndex != -1)
            {
                if (Sides[unit.Side].GetUnits(sideUnitIndex) == _wall)
                {
                    _wall = null;
                }

                Sides[unit.Side].Delete(sideUnitIndex);
                Sides[unit.Side].UnitsChangedFlags[0] = 1;
                if (!troop.IsDisposed && !troop.IsRetired)
                {
                    for (int damageTypeOrdinal = (int)DamageType.Fire; damageTypeOrdinal <= (int)DamageType.NonSpecific; damageTypeOrdinal++)
                    {
                        DamageType damageType = (DamageType)damageTypeOrdinal;
                        int strength = troop.GetStrength(damageType);
                        // deviations.md section 95. The original adds strength when deleting a unit.
                        Sides[unit.Side].Strength[(int)damageType] += GateSwitches.EmulateOriginalBugs ? strength : -strength;
                    }
                }
            }

            Invalid = 1;
            _allUnits.Delete(unitIndex);
            unit.Dispose();
        }
    }

    // Removes a slot whose troop is retired or disposed. The original keeps that troop by count
    // (CombatPredictor.pas:13 and 22) and DeleteUnit then adds its strength. Keeping a dead unit
    // in the prediction is a bug, so the slot leaves with no strength read.
    internal void PruneDepartedUnits()
    {
        int prunedSides = 0;
        for (int i = _allUnits.Count - 1; i >= 0; i--)
        {
            CombatPredictorUnit unit = _allUnits.GetUnits(i);
            Troop? cachedTroop = unit.Troop;
            if (cachedTroop is { IsDisposed: true } or { IsRetired: true })
            {
                int sideIndex = Sides[unit.Side].IndexOfCpuId(unit.CpuId);
                if (sideIndex != -1)
                {
                    if (Sides[unit.Side].GetUnits(sideIndex) == _wall)
                    {
                        _wall = null;
                    }

                    Sides[unit.Side].Delete(sideIndex);
                    Sides[unit.Side].UnitsChangedFlags[0] = 1;
                }

                Invalid = 1;
                // The cached results counted the unit this prune removes.
                _superiority = -1;
                _efficiency = -1;
                _allUnits.Delete(i);
                // ExecuteCombatRound prunes and then walks _activeUnits. Drop the wrapper here so
                // that walk does not call a predictor unit this prune just disposed.
                int activeIndex = _activeUnits.IndexOf(unit);
                if (activeIndex != -1)
                {
                    _activeUnits.Delete(activeIndex);
                }

                unit.Dispose();
                prunedSides |= 1 << unit.Side;
            }
        }

        if (!GateSwitches.EmulateOriginalBugs && prunedSides != 0)
        {
            DamageType[] damageTypes = Enum.GetValues<DamageType>();
            for (int side = 0; side <= 1; side++)
            {
                if ((prunedSides & (1 << side)) == 0)
                {
                    continue;
                }

                // deviations.md section 95. Rebuild without reading a disposed troop.
                Sides[side].Reset();
                for (int i = Sides[side].Count - 1; i >= 0; i--)
                {
                    Troop? troop = Sides[side].GetUnits(i).Troop;
                    if (troop is { IsDisposed: false, IsRetired: false })
                    {
                        foreach (DamageType damageType in damageTypes)
                        {
                            Sides[side].Strength[(int)damageType] += troop.GetStrength(damageType);
                        }
                    }
                }
            }
        }
    }

    // CombatPredictor.pas:489
    // A retired troop is gone for the AI, so it gets no slot and adds no strength. A disposed troop
    // throws from its strength read.
    public CombatPredictorUnit? AddUnit(Troop troop, int side, int behindWall)
    {
        if (troop is { IsRetired: true, IsDisposed: false })
        {
            return null;
        }

        CombatPredictorUnit unit = new();
        unit.Setup(troop, predictor: (CombatPredictor)(object)this, side);
        unit.BehindWall = behindWall;
        _ = _allUnits.Add(unit);
        _ = Sides[side].Add(unit);
        Sides[side].UnitsChangedFlags[0] = 1;
        for (int damageTypeOrdinal = (int)DamageType.Fire; damageTypeOrdinal <= (int)DamageType.NonSpecific; damageTypeOrdinal++)
        {
            DamageType damageType = (DamageType)damageTypeOrdinal;
            int strength = troop.GetStrength(damageType);
            Sides[side].Strength[(int)damageType] += strength;
        }

        Invalid = 1;
        return unit;
    }

    // CombatPredictor.pas:504
    public void AddUnit(Troop troop) => AddUnit(troop, side: 0, behindWall: 0);

    // CombatPredictor.pas:507
    public void AddUnits(UnitCollection units)
    {
        for (int i = 0, last = units.Count - 1; i <= last; i++)
        {
            AddUnit(units.GetUnit(i));
        }
    }

    // CombatPredictor.pas:514
    public void AddOpponent(Troop troop, int behindWall) => AddUnit(troop, side: 1, behindWall);

    // CombatPredictor.pas:517
    public void AddOpponents(UnitList units, int behindWall)
    {
        for (int i = 0, last = units.Count - 1; i <= last; i++)
        {
            AddOpponent(units.GetUnit(i), behindWall);
        }
    }

    // CombatPredictor.pas:524
    public void AddWall(WallType wallType)
    {
        if (wallType == WallType.None)
        {
            // { Preserve the original assertion diagnostic. }
            Assert(false, message: "Use DeleteWall instead!", file: "D:\\AoWDev\\AoWE\\inc\\CombatPredictor.pas", line: 18391);
        }

        CombatPredictorUnit? wallUnit = _wall;
        if (wallUnit is null)
        {
            WallCombatant wall = new(null) { Holder = Creator.CreationHolder() };
            wall.MarkPredictorOwned();
            wall.SetWallType(wallType);
            wall.Hits = (wall.Hits + 5).TruncateToSByte();
            wall.HitPoints = (wall.HitPoints + 5).TruncateToSByte();
            _wall = AddUnit(wall, side: 1, behindWall: 0);
        }
        else
        {
            // AddWall is the only writer of a non-null _wall, and it always wraps a WallCombatant it created.
            // AddUnit set up the wall unit with its combatant.
            ((WallCombatant)wallUnit.Troop!).SetWallType(wallType);
        }
    }

    // CombatPredictor.pas:714
    public void DeleteWall()
    {
        CombatPredictorUnit? wall = _wall;
        if (wall is not null)
        {
            // A unit has its troop until it leaves the lists.
            DeleteUnit(wall.Troop!);
            _wall = null;
        }
    }

    // CombatPredictor.pas:725
    public void DeleteUnits()
    {
        for (int i = Sides[0].Count - 1; i >= 0; i--)
        {
            // A unit has its troop until it leaves the lists.
            DeleteUnit(Sides[0].GetUnits(i).Troop!);
        }
    }

    // CombatPredictor.pas:732
    public void DeleteOpponents()
    {
        for (int i = Sides[1].Count - 1; i >= 0; i--)
        {
            // A unit has its troop until it leaves the lists.
            DeleteUnit(Sides[1].GetUnits(i).Troop!);
        }
    }

    // CombatPredictor.pas:739
    public void InitializeAdjacentArmies(ArmyHexSprite ownArmyHexSprite, int x, int y, int mapLevel)
    {
        GameEngine engine = Creator.GetEngine()!;
        AddUnits(ownArmyHexSprite.Army.Units);
        MapLevel level = engine.StrategicMap.MapContainer.GetMapLevel(mapLevel);
        Army ownArmy = ownArmyHexSprite.Army;
        byte playerNumber = (byte)PlayerIdExtensions.ToOriginal(ownArmy.Player);
        int relation = ownArmy.IndependentRelation.TruncateToByte();

        int defendingPlayerNumber = PlayerIdExtensions.ToOriginal(level.GetField(x, y).GetPlayer()).TruncateToByte();
        int defenderRelation = level.GetField(x, y).GetIndependentRelation();
        if (defendingPlayerNumber != 255)
        {
            MapField targetField = level.GetField(x, y);
            WallType wallType = (WallType)(level.GetField(x, y).Ask<PlayerStructure, int>((structure, visit) => structure.GetWallType(targetField, visit: visit)) ?? 0);
            if (wallType != WallType.None)
            {
                AddWall(wallType);
                WallTerrain = targetField.TerrainNumber;
            }
            HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, x, y, radius: 0);
            while (walk.Radius <= 1)
            {
                if (walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height)
                {
                    ArmyHexSprite? armyHexSprite = level.GetField(walk.X, walk.Y).GetArmyHexSprite();
                    if (armyHexSprite is not null && armyHexSprite != ownArmyHexSprite)
                    {
                        CombatSideIndex side = CombatAbilityTables.GetCombatSide(playerNumber.TruncateToSByte(), attackerRelation: ((byte)relation).TruncateToSByte(), defender: PlayerId.FromOriginal(defendingPlayerNumber.TruncateToSByte()), defenderRelation: defenderRelation.TruncateToSByte(), playerNumber: (sbyte)PlayerIdExtensions.ToOriginal(armyHexSprite.Army.Player), relation: armyHexSprite.Army.IndependentRelation, engine: engine);
                        if (side != CombatSideIndex.Neutral)
                        {
                            MapField field = level.GetField(x, y);
                            MapField walkedField = level.GetField(walk.X, walk.Y);
                            WallType adjacentWallType = (WallType)(field.Ask<PlayerStructure, int>((structure, visit) => structure.GetWallType(walkedField, visit: visit)) ?? 0);
                            for (int i = 0, last = armyHexSprite.Army.Units.Count - 1; i <= last; i++)
                            {
                                Troop? troop = armyHexSprite.Army.Units.GetUnit(i);
                                if (troop.ValidTerrain(terrainType: field.TerrainNumber, overlayType: field.OverlayType.ToOriginal()))
                                {
                                    _ = AddUnit(troop, side: ((int)side).TruncateToByte(), behindWall: adjacentWallType != WallType.None ? 1 : 0);
                                }
                            }
                        }
                    }
                }

                HexNumberWalkData.WalkToNextHexNumber(ref walk);
            }
        }
    }

    // CombatPredictor.pas:790
    public void InitializeAdjacentOpponents(byte playerNumber, int relation, int x, int y, int mapLevel)
    {
        GameEngine engine = Creator.GetEngine()!;
        MapLevel level = engine.StrategicMap.MapContainer.GetMapLevel(mapLevel);
        int defendingPlayerNumber = PlayerIdExtensions.ToOriginal(level.GetField(x, y).GetPlayer()).TruncateToByte();
        int defenderRelation = level.GetField(x, y).GetIndependentRelation();
        if (defendingPlayerNumber != 255)
        {
            MapField targetField = level.GetField(x, y);
            WallType wallType = (WallType)(level.GetField(x, y).Ask<PlayerStructure, int>((structure, visit) => structure.GetWallType(targetField, visit: visit)) ?? 0);
            if (wallType != WallType.None)
            {
                AddWall(wallType);
                WallTerrain = targetField.TerrainNumber;
            }
            HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, x, y, radius: 0);
            while (walk.Radius <= 1)
            {
                if (walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height)
                {
                    ArmyHexSprite? armyHexSprite = level.GetField(walk.X, walk.Y).GetArmyHexSprite();
                    if (armyHexSprite is not null)
                    {
                        CombatSideIndex side = CombatAbilityTables.GetCombatSide(playerNumber.TruncateToSByte(), attackerRelation: ((byte)relation).TruncateToSByte(), defender: PlayerId.FromOriginal(defendingPlayerNumber.TruncateToSByte()), defenderRelation: defenderRelation.TruncateToSByte(), playerNumber: (sbyte)PlayerIdExtensions.ToOriginal(armyHexSprite.Army.Player), relation: armyHexSprite.Army.IndependentRelation, engine: engine);
                        if (side == CombatSideIndex.Defender)
                        {
                            MapField field = level.GetField(x, y);
                            MapField walkedField = level.GetField(walk.X, walk.Y);
                            WallType adjacentWallType = (WallType)(field.Ask<PlayerStructure, int>((structure, visit) => structure.GetWallType(walkedField, visit: visit)) ?? 0);
                            for (int i = 0, last = armyHexSprite.Army.Units.Count - 1; i <= last; i++)
                            {
                                Troop? troop = armyHexSprite.Army.Units.GetUnit(i);
                                if (troop.ValidTerrain(terrainType: field.TerrainNumber, overlayType: field.OverlayType.ToOriginal()))
                                {
                                    _ = AddUnit(troop, side: ((int)side).TruncateToByte(), behindWall: adjacentWallType != WallType.None ? 1 : 0);
                                }
                            }
                        }
                    }
                }

                HexNumberWalkData.WalkToNextHexNumber(ref walk);
            }
        }
    }

    // CombatPredictor.pas:835
    public int GetSuperiority()
    {
        PruneDepartedUnits();
        if (_superiority == -1)
        {
            CombatPredictorUnit unit;
            int totalValue;
            int remainingValue;
            int combatValue;
            if (Result == 3)
            {
                totalValue = 0;
                remainingValue = 0;
                for (int i = Sides[0].Count - 1; i >= 0; i--)
                {
                    unit = Sides[0].List[i]!;
                    combatValue = unit.CombatValueTotal;
                    totalValue += combatValue;
                    if (unit.HitPoints > 0)
                    {
                        remainingValue += unit.HitPoints * combatValue / unit.InitialHitPoints;
                    }
                }

                _superiority = totalValue == remainingValue ? 999 : remainingValue > 0 ? totalValue * 100 / (totalValue - remainingValue) : 100;
            }
            else
            {
                if (Result is 2 or 4 or 8)
                {
                    totalValue = 0;
                    remainingValue = 0;
                    for (int i = Sides[1].Count - 1; i >= 0; i--)
                    {
                        unit = Sides[1].List[i]!;
                        combatValue = unit.CombatValueTotal;
                        totalValue += combatValue;
                        if (unit.HitPoints > 0)
                        {
                            remainingValue += unit.HitPoints * combatValue / unit.InitialHitPoints;
                        }
                    }

                    _superiority = totalValue == 0 ? 0 : remainingValue > 0 ? (totalValue - remainingValue) * 100 / totalValue : 100;
                }
                else
                {
                    _superiority = Result == 6 ? 200 : 0;
                }
            }
        }

        return _superiority;
    }

    // CombatPredictor.pas:872
    public int GetEfficiency()
    {
        PruneDepartedUnits();
        Span<int> lost = stackalloc int[2];
        if (_efficiency == -1)
        {
            for (int sideOrdinal = 0; sideOrdinal <= 1; sideOrdinal++)
            {
                int side = sideOrdinal.TruncateToByte();
                lost[side] = 0;
                for (int i = Sides[side].Count - 1; i >= 0; i--)
                {
                    CombatPredictorUnit unit = Sides[side].List[i]!;
                    if (unit.Troop is null || unit.Troop.IsDisposed)
                    {
                        Debug.Assert(unit.Troop is null, message: "CombatPredictor timing gate broke: cached troop was disposed before GetEfficiency.");
                        continue;
                    }

                    if (unit.Troop.IsRetired)
                    {
                        continue;
                    }

                    if (unit.Status.Contains(CombatPredictorUnitStatuses.Destroyed))
                    {
                        int obtainValue = unit.Troop.GetObtainValue();
                        lost[side] += obtainValue;
                    }
                    else
                    {
                        if (unit.HitPoints < unit.InitialHitPoints)
                        {
                            int obtainValue = unit.Troop.GetObtainValue();
                            // deviations.md section 91. The original counts hit points left as the loss.
                            // The corrected numerator and denominator use floating point before multiplying, so their
                            // integer operands cannot overflow. A surviving unit has 0 < HitPoints < InitialHitPoints.
                            double loss = GateSwitches.EmulateOriginalBugs
                                ? (double)(obtainValue * unit.HitPoints) / (unit.InitialHitPoints * 2)
                                : (double)obtainValue * (unit.InitialHitPoints - unit.HitPoints) / ((double)unit.InitialHitPoints * 2);
                            lost[side] += Round(loss);
                        }
                    }
                }
            }

            _efficiency = lost[0] != 0 ? lost[1] * 100 / lost[0] : lost[1] != 0 || Sides[1].Count == 0 ? 999 : 100;
        }

        return _efficiency;
    }

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    private readonly record struct RequiredUnit(CombatPredictorUnit Unit, int Score)
    {
        public bool Equals(RequiredUnit other)
            => throw new NotSupportedException("RequiredUnit does not support value equality or identity hashing (issue 417).");

        public override int GetHashCode()
            => throw new NotSupportedException("RequiredUnit does not support identity hashing on the game thread (issue 417).");
    }

    // CombatPredictor.pas:899
    public void ListRequiredUnits(UnitUserList? required, UnitUserList? optional, UnitUserList? useless, int superiority)
    {
        PruneDepartedUnits();
        EnableAllUnits();
        Validate();
        CombatPredictorUnit unit;
        if (GetSuperiority() > superiority && Sides[0].Count != 0)
        {
            List<RequiredUnit> rankedUnits = [];
            int total = 0;
            for (int i = Sides[0].Count - 1; i >= 0; i--)
            {
                unit = Sides[0].List[i]!;
                int score = unit.IncomingCombatValue != 0 ? unit.CombatValueTotal * 100 / unit.IncomingCombatValue : 9_999;

                total += unit.CombatValueTotal;
                rankedUnits.Add(new RequiredUnit(unit, Score: score));
            }

            rankedUnits.SortDelphiDescending(key: requiredUnit => requiredUnit.Score);
            int minimum = 1;
            int maximum = rankedUnits.Count;
            int count;
            if (superiority != 0 && GetSuperiority() != 0)
            {
                int budget = Round((double)((double)((double)100 / superiority) - ((double)100 / GetSuperiority())) * (total * 0.65));
                count = rankedUnits.Count;
                while (count > 1 && budget > 0)
                {
                    count -= 1;
                    budget -= rankedUnits[count].Unit.CombatValueTotal;
                }

                if (count < minimum)
                {
                    count = minimum;
                }

                if (count >= maximum)
                {
                    count = maximum - 1;
                }
            }
            else
            {
                count = maximum - 1;
            }

            int previous = maximum;
            bool done = rankedUnits.Count <= 1;
            while (!done)
            {
                for (int i = count - 1; i >= 0; i--)
                {
                    rankedUnits[i].Unit.SetEnabled(1);
                }

                for (int i = rankedUnits.Count - 1; i >= count; i--)
                {
                    rankedUnits[i].Unit.SetEnabled(0);
                }

                _ = Execute();
                if (GetSuperiority() >= superiority)
                {
                    previous = count;
                    done = minimum == previous;
                    if (!done)
                    {
                        count -= 1;
                        if (count > minimum && GetSuperiority() - superiority > 300 / rankedUnits.Count)
                        {
                            count -= 1;
                        }

                        if (count > minimum && GetSuperiority() - superiority > 600 / rankedUnits.Count)
                        {
                            count -= 1;
                        }
                    }
                }
                else
                {
                    if (GetSuperiority() < superiority)
                    {
                        minimum = count + 1;
                        done = previous == minimum;
                        if (!done)
                        {
                            count += 1;
                            if (count + 1 != previous && superiority - GetSuperiority() > 300 / rankedUnits.Count)
                            {
                                count += 1;
                            }

                            if (count + 1 != previous && superiority - GetSuperiority() > 600 / rankedUnits.Count)
                            {
                                count += 1;
                            }
                        }
                    }
                }
            }

            if (required is not null)
            {
                for (int i = 0; i <= minimum - 1; i++)
                {
                    AddLiveUnit(required, troop: rankedUnits[i].Unit.Troop, caller: nameof(ListRequiredUnits));
                }
            }

            if (optional is not null)
            {
                for (int i = rankedUnits.Count - 1; i >= minimum; i--)
                {
                    AddLiveUnit(optional, troop: rankedUnits[i].Unit.Troop, caller: nameof(ListRequiredUnits));
                }
            }

            if (useless is not null)
            {
                for (int i = rankedUnits.Count - 1; i >= minimum; i--)
                {
                    unit = rankedUnits[i].Unit;
                    if (unit.CombatValueTotal <= 0)
                    {
                        AddLiveUnit(useless, troop: unit.Troop, caller: nameof(ListRequiredUnits));
                    }
                }
            }
        }
        else
        {
            for (int i = Sides[0].Count - 1; i >= 0; i--)
            {
                unit = Sides[0].List[i]!;
                AddLiveUnit(unit.CombatValueTotal == 0 ? useless : required, troop: unit.Troop, caller: nameof(ListRequiredUnits));
            }
        }
    }

    // CombatPredictor.pas:988
    public void ListRequiredUnits(UnitUserList required, int superiority) => ListRequiredUnits(required, optional: null, useless: null, superiority);

    // CombatPredictor.pas:991
    public void ListOptionalUnits(UnitUserList optional, int superiority) => ListRequiredUnits(null, optional, useless: null, superiority);

    // CombatPredictor.pas:994
    public void ListUselessUnits(UnitList useless)
    {
        PruneDepartedUnits();
        for (int i = Sides[0].Count - 1; i >= 0; i--)
        {
            CombatPredictorUnit unit = Sides[0].List[i]!;
            if (unit.CombatValueTotal <= 0)
            {
                AddLiveUnit(useless, troop: unit.Troop, caller: nameof(ListUselessUnits));
            }
        }
    }

    private static void AddLiveUnit(UnitUserList? list, Troop? troop, string caller)
    {
        if (list is null || troop is null)
        {
            return;
        }

        if (troop.IsDisposed)
        {
            Debug.Assert(false, message: $"CombatPredictor timing gate broke: cached troop was disposed before {caller}.");
            return;
        }

        if (troop.IsRetired)
        {
            return;
        }

        _ = list.AddUnit(troop);
    }

    private static void AddLiveUnit(UnitList? list, Troop? troop, string caller)
    {
        if (list is null || troop is null)
        {
            return;
        }

        if (troop.IsDisposed)
        {
            Debug.Assert(false, message: $"CombatPredictor timing gate broke: cached troop was disposed before {caller}.");
            return;
        }

        if (troop.IsRetired)
        {
            return;
        }

        _ = list.AddUnit(troop);
    }

    // CombatPredictor.pas:1004
    public int Usefullness(Troop troop)
    {
        PruneDepartedUnits();
        EnableAllUnits();
        Validate();
        CombatPredictorUnit unit = new();
        unit.Setup(troop, predictor: (CombatPredictor)(object)this, side: 0);
        CombatPredictorUnit? wall = _wall;
        int result;
        int index;
        bool isUseful;
        if (wall is not null && wall.HitPoints > 0)
        {
            // This call makes the list that the lines below read.
            unit.UpdateWallTargets();
            result = unit.WallCombatValue;
            isUseful = unit.WallTargets!.FindLastIndex(_wall, match: static (wall, target) => target.CombatValue > 0 && target.Unit == wall && target.Unit.HitPoints > 0) != -1;
            if (isUseful)
            {
                result |= 0b1000_0000_0000_0000_0000_0000;
            }
        }
        else
        {
            // This call makes the list that the lines below read.
            unit.UpdateTargets();
            result = unit.CombatValue;
            index = Sides[0].Count;
            bool areAllDead = true;
            while (index != 0 && areAllDead)
            {
                index -= 1;
                areAllDead = Sides[0].GetUnits(index).Status.Contains(CombatPredictorUnitStatuses.Destroyed);
            }

            (CombatPredictorUnit? soughtWall, int resultCode, bool dead) state = (_wall, Result, areAllDead);
            isUseful = unit.Targets!.FindLastIndex(state, match: static (sought, target) => target.CombatValue > 0 && target.Unit != sought.soughtWall && (target.Unit.HitPoints > 0 || sought.resultCode == 3 || sought.dead)) != -1;

            if (isUseful)
            {
                result |= 0b1000_0000_0000_0000_0000_0000;
            }
        }

        unit.Dispose();
        return result;
    }
}
