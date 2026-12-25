// Translated from AoWE.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.AI.Groups;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Host;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;
using Aow.Rtl.Host;

namespace Aow.Game.Commands;

// mode, unit IDs, selection, army sprite, moving/target player, target, destination, animate
public class MoveArmyTokenEvent(CustomNode? owner) : MoveTokenEvent(owner)
{

    public new const int ClassId = 135_424;

    public ArmyMoveModes Mode { get; protected set; }

    private readonly List<int> _unitIds = [];

    // The stored default of _unitIds, 0 from the constructor. A load keeps a different one.
    private int _unitIdsDefault;

    public int Selection { get; protected set; }
    // The army that moves. Validate and Setup find it, and the steps of the move read on. Null before
    // that, for a rejected move and after the army left its field, for which a reader asks
    // ArmyHexSpriteOrNull.
    [AllowNull]
    public ArmyHexSprite ArmyHexSprite { get => field!; protected set; }
    public ArmyHexSprite? ArmyHexSpriteOrNull => ArmyHexSprite;

    private PlayerId? _player = PlayerId.Independent;

    public PlayerId? TargetPlayer { get; private set; } = PlayerId.Independent;
    public MapCoordinate Target { get; private set; }

    private MapCoordinate Destination { get; set; }

    private bool _animate;

    // MoveT.PAS:2066
    public override void Dispose() => base.Dispose();

    // The game catches a failure of the move and goes on, so the army stops first. FinishMove then joins it with an
    // army of its player on the hex, or takes it from the hex of another army (deviations.md sections 182 and 220).
    public override ExecuteResult Execute(TokenExecutor executor)
    {
        try
        {
            return base.Execute(executor);
        }
        catch
        {
            // An army that is gone has nothing to stop, and the failure of the move is the one to report.
            if (ArmyHexSpriteOrNull is { ArmyOrNull: { } army } armyHexSprite)
            {
                army.Mode &= ~ArmyModes.Moving;
                armyHexSprite.CancelMove();
                if (armyHexSprite.OwnerOrNull is not null)
                {
                    TeardownSequence.RunRelease(name: "move", release: FinishMove);
                }
            }

            throw;
        }
    }

    // MoveT.PAS:2093
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        _unitIdsDefault = persister.Int32List(name: "UnitIds", list: _unitIds, defaultValue: _unitIdsDefault);
        _player = persister.OptionalPlayer(name: "Player", value: _player, width: IdWidth.UnsignedByte, fallback: 0);
        Target = persister.Coordinate(name: "Target", value: Target, width: CoordinateWidth.Byte);
        TargetPlayer = persister.OptionalPlayer(name: "TargetPlayer", value: TargetPlayer, width: IdWidth.UnsignedByte, fallback: 0);
        Mode = persister.Set("Mode", value: Mode);
        Destination = persister.Coordinate(name: "Destination", value: Destination, width: CoordinateWidth.Byte);
    }

    // MoveT.PAS:2137
    public override bool Validate()
    {
        int index = Path.Count - 1;
        bool result = true;
        if (index < 1)
        {
            result = false;
        }
        else
        {
            ArmyHexSprite = GetMapField(Path[index].Location).GetArmyHexSprite();
            if (ArmyHexSpriteOrNull is null)
            {
                result = false;
            }
            else
            {
                index = _unitIds.Count;
                Selection = 0;
                while (index != 0 && result)
                {
                    index -= 1;
                    int unitId = _unitIds[index];
                    int unitIndex = ArmyHexSprite.Army.Units.IndexOfId(unitId);
                    if (unitIndex != -1)
                    {
                        Selection = (Selection | (1 << unitIndex)).TruncateToByte();
                    }

                    int unitIdForResult = _unitIds[index];
                    result = ArmyHexSprite.Army.Units.IndexOfId(unitIdForResult) != -1;
                }

                MoveControlSettings settings = RefCountedInitialization.Run(
                    () => new MoveControlSettings(null),
                    initialize: built => built.Holder = CreationHolder());
                RefCountedInitialization.HandOffAndRelease(settings, handOff: () =>
                {
                    settings.SetupArmy(ArmyHexSprite, Selection);
                    settings.Mode |= MoveModes.AI;
                    // A human move is checked on explored terrain only. A CPU move is not. A driven
                    // human is checked the way a CPU seat is.
                    StrategicMap strategicMap = GetEngine().StrategicMap;
                    if (!HeadlessHooks.HandSeatToAI(strategicMap.Players.GetPlayers(ArmyHexSprite.Army.Player).PlayerType) && strategicMap.ExplorationEnabled)
                    {
                        settings.Mode |= MoveModes.ExploredTerrainOnly;
                    }

                    result = result && strategicMap.MoveControl.ValidPath(settings, Path);
                    result = result && ArmyHexSprite.Army.Player == _player;
                    sbyte targetPlayerNumber = (sbyte)PlayerIdExtensions.ToOriginal(GetEngine().StrategicMap.MapContainer.GetField(Target.X, Target.Y, Target.MapLevel).GetPlayer());
                    result = result && (targetPlayerNumber == PlayerIdExtensions.ToOriginal(TargetPlayer) || targetPlayerNumber == PlayerIdExtensions.ToOriginal(ArmyHexSprite.Army.Player));
                    if (Mode.Contains(ArmyMoveModes.BuildRoads))
                    {
                        bool isAffordable = result;
                        if (isAffordable)
                        {
                            int movePoints = ArmyHexSprite.Army.MovePoints(Selection);
                            isAffordable = AbilityRules.RoadConstructionCost(_player, Path, movePoints, engine: GetEngine()) <= GetEngine().StrategicMap.Players.GetPlayers(_player).Gems;
                        }

                        result = isAffordable;
                    }
                });
            }
        }

        // A rejected CPU move invalidates the executor so the group picks another. A driven human
        // does the same. A human who plays the turn leaves the executor alone.
        // The player creates the executor with its AI control.
        if (!result && HeadlessHooks.HandSeatToAI(GetEngine().StrategicMap.Players.GetPlayers(_player).PlayerType) && GetEngine().StrategicMap.Players.GetPlayers(_player).AIControl.MoveExecutor!.Status == AIMoveExecutorStatus.Busy)
        {
            GetEngine().StrategicMap.Players.GetPlayers(_player).AIControl.MoveExecutor!.InvalidateMove(ArmyHexSpriteOrNull, Selection);
        }

        return result;
    }

    // MoveT.PAS:2183
    public override void InitializeMove()
    {
        base.InitializeMove();
        _animate = false;
        int last = Path.Count - 1;
        Selection = ArmyHexSprite.Army.ValidateSelection(Selection);
        int validateSelection = ArmyHexSprite.Army.ValidateSelection(255);
        if (Selection != validateSelection)
        {
            ArmyHexSprite armyHexSprite = new(null) { Holder = CreationHolder() };
            try
            {
                armyHexSprite.Army.SetPlayer(ArmyHexSprite.Army.Player);
                _ = armyHexSprite.Army.AddUnitSelection(ArmyHexSprite.Army.Units, Selection);
                PathStep stepForLevel = Path[last];
                PathStep stepForY = Path[last];
                PathStep stepForX = Path[last];
                _ = armyHexSprite.PlacePrivate(GetEngine().StrategicMap.MapContainer, stepForX.Location.X, stepForY.Location.Y, hexLevel: stepForLevel.Location.MapLevel);
            }
            catch
            {
                armyHexSprite.GiveUnitsBack(ArmyHexSprite.Army);
                throw;
            }

            ArmyHexSprite.Army.ResetDestinationPosition();
            if (ArmyHexSprite.GetSelected())
            {
                GetEngine().StrategicMap.Selection.UnselectLocation();
                GetEngine().StrategicMap.Selection.SelectLocationHexSprite(armyHexSprite);
                GetEngine().StrategicMap.SelectedArmy.DeactivateMoveSelection();
            }

            ArmyHexSprite = armyHexSprite;
            Selection = 255;
        }
        else
        {
            if (ArmyHexSprite.GetSelected())
            {
                GetEngine().StrategicMap.SelectedArmy.DeactivateMoveSelection();
            }
        }

        Army army = ArmyHexSprite.Army;
        army.Mode |= ArmyModes.Moving;
        army.Destination = new MapCoordinate(Destination.X, Destination.Y, Destination.MapLevel);
    }

    // MoveT.PAS:2221
    public override void FinishMove()
    {
        base.FinishMove();
        if (ArmyHexSpriteOrNull is not null)
        {
            bool isSelected = ArmyHexSprite.GetSelected();
            ArmyHexSprite? armyHexSprite = FindRestingArmy();
            // The original does not ask for the player or the room of the army (deviations.md section 220).
            if (!GateSwitches.EmulateOriginalBugs && armyHexSprite is not null && !CanJoin(armyHexSprite))
            {
                LeaveSharedHex();
                if (ArmyHexSpriteOrNull is null)
                {
                    return;
                }

                armyHexSprite = FindRestingArmy();
                if (armyHexSprite is not null && !CanJoin(armyHexSprite))
                {
                    armyHexSprite = null;
                }
            }

            if (armyHexSprite is not null)
            {
                ArmyHexSprite armyHexSprite2 = ArmyHexSprite;
                armyHexSprite2.Army.UserMode = ArmyHexSprite.Army.UserMode & armyHexSprite.Army.UserMode;
                ArmyHexSprite = armyHexSprite2;
                armyHexSprite.Army.AssignSettings(ArmyHexSprite.Army);
                _ = armyHexSprite.Army.AddUnitSelection(ArmyHexSprite.Army.Units, selection: 255);
                ArmyHexSprite = armyHexSprite;
                if (isSelected)
                {
                    GetEngine().StrategicMap.SelectedArmy.Select(armyHexSprite);
                    GetEngine().StrategicMap.SelectedArmy.DeactivateMoveSelection();
                }
            }

            ArmyHexSprite armyHexSprite3 = ArmyHexSprite;
            armyHexSprite3.Army.Mode = ArmyHexSprite.Army.Mode & ~ArmyModes.Moving;
            ArmyHexSprite = armyHexSprite3;
            ArmyHexSprite.CancelMove();
            if (isSelected)
            {
                GetEngine().StrategicMap.SelectedArmy.ActivateMoveSelection();
                GetEngine().StrategicMap.SelectedArmy.Update();
                if (Mode.Contains(ArmyMoveModes.SelectEndLocation))
                {
                    int hexLevel = ArmyHexSprite.HexLevel;
                    int hexY = ArmyHexSprite.HexY;
                    int hexX = ArmyHexSprite.HexX;
                    GetEngine().StrategicMap.Selection.SelectLocationHex(hexX, hexY, hexLevel);
                }
            }
        }
    }

    // The army on the hex of this one that does not move.
    private ArmyHexSprite? FindRestingArmy()
    {
        MapField field = ArmyHexSprite.Owner!;
        ArmyHexSprite.SetOwner(null);
        ArmyHexSprite? restingArmyHexSprite = GetNoneMovingArmyHexSprite(field);
        ArmyHexSprite.SetOwner(field);
        return restingArmyHexSprite;
    }

    protected bool CanJoin(ArmyHexSprite restingArmyHexSprite)
        => restingArmyHexSprite.Army.Player == ArmyHexSprite.Army.Player
            && restingArmyHexSprite.Army.CanAddUnitSelection(ArmyHexSprite.Army.Units, selection: 255) == AddUnitsResult.Ok;

    // The one rule for an army that arrives on the hex of an army that it cannot join (deviations.md section 220).
    // It goes back along its path to the last hex where it can stand, if possible one that does not hurt it, or
    // else to the nearest free hex. A hex of the path that hurts it can kill it.
    private void LeaveSharedHex()
    {
        ArmyHexSprite armyHexSprite = ArmyHexSprite;
        List<MapField> wayBack = [];
        for (int stepIndex = MoveIndex + 1; stepIndex < Path.Count; stepIndex++)
        {
            MapField field = GetMapField(Path[stepIndex].Location);
            bool canStand = GetNoneMovingArmyHexSprite(field) is { } restingArmyHexSprite
                ? CanJoin(restingArmyHexSprite)
                : field.GetPlayer() is null || field.GetPlayer() == armyHexSprite.Army.Player;
            if (canStand)
            {
                wayBack.Add(field);
            }
        }

        MapField? backField = wayBack.Find(field => !armyHexSprite.IsEndangeredOn(field)) ?? wayBack.FirstOrDefault();
        if (backField is null)
        {
            _ = armyHexSprite.Place(armyHexSprite.HexX, armyHexSprite.HexY, mapLevel: armyHexSprite.HexLevel, mode: ArmyPlaceModes.ScanArea | ArmyPlaceModes.EnableOwnPlayerLocation);
            return;
        }

        _ = armyHexSprite.MoveTo(backField, moveCost: 0);
        if (backField.FindChildIndex(armyHexSprite) == -1)
        {
            ArmyHexSprite = null;
        }
    }

    // MoveT.PAS:2368
    public override MoveStatus DefaultMove()
    {
        if (!ArmyHexSprite.Moving())
        {
            if (CanMoveNext())
            {
                SetupNextMove();
                return !Animating() ? ExecuteMove() : MoveStatus.Moving;
            }
            else
            {
                return MoveStatus.Failed;
            }
        }
        else
        {
            if (Animating())
            {
                UpdateAnimation();
                StrategicMap strategicMap = GetEngine().StrategicMap;
                bool isWatched = ArmyHexSprite.Army.Player == strategicMap.SeatedPlayer;
                if (!isWatched)
                {
                    int hexLevel = ArmyHexSprite.HexLevel;
                    int hexY = ArmyHexSprite.HexY;
                    int hexX = ArmyHexSprite.HexX;
                    isWatched = strategicMap.Watching(hexX, hexY, L: hexLevel, radius: 0);
                }

                if (isWatched)
                {
                    ArmyHexSprite.PlayMoveSfx();
                }

                return !Animating() ? ExecuteMove() : MoveStatus.Moving;
            }
            else
            {
                return MoveStatus.Failed;
            }
        }
    }

    // MoveT.PAS:2304
    public virtual bool Animating() => ArmyHexSprite.GetMoveStatus() is < 100 and not -1;

    // MoveT.PAS:2309
    public virtual void UpdateAnimation() => ArmyHexSprite.MoveNext();

    // MoveT.PAS:2342
    public virtual void SetupNextMove()
    {
        if ((MoveVisible(MoveIndex) || _animate) && (Path[MoveIndex].Location.MapLevel == GetEngine().StrategicMap.ViewMapLevel || GetEngine().StrategicMap.ShowIndependentMoves))
        {
            _animate = true;
            int direction = GetDirection(MoveIndex);
            bool isInstant;
            if (direction == 0)
            {
                direction = GetHexDirection(MoveIndex);
                isInstant = true;
            }
            else
            {
                isInstant = false;
            }

            _ = (sbyte)ArmyHexSprite.MoveFirst(direction, instant: isInstant);
            if (ObserveMove(MoveIndex - 1))
            {
                MapField field = GetMapField(Path[MoveIndex - 1].Location);
                _ = GetEngine().StrategicMap.ValidateObservation(ArmyHexSprite.Army.Player, field.HexX, field.HexY, field.HexLevel, radius: 0);
            }
        }
    }

    // MoveT.PAS:2312
    public virtual bool CanMoveNext()
    {
        bool result = false;
        bool isBlocked = false;
        int stepIndex = MoveIndex;
        while (stepIndex != 0 && !(isBlocked || result))
        {
            stepIndex -= 1;
            MapField field = GetMapField(Path[stepIndex].Location);
            result = field.GetPlayer() is null;
            if (!result)
            {
                ArmyHexSprite? armyHexSprite = GetNoneMovingArmyHexSprite(field);
                if (armyHexSprite is not null)
                {
                    if (armyHexSprite.Army.Player == ArmyHexSprite.Army.Player)
                    {
                        result = ArmyHexSprite.Army.CanCombine(armyHexSprite.Army, selection: 255);
                    }
                    else
                    {
                        // { Original queries the moving player toward the other army. }
                        if (GetEngine().StrategicMap.Players.GetDiplomaticRelation(ArmyHexSprite.Army.Player, otherPlayer: armyHexSprite.Army.Player) != DiplomaticRelation.Alliance)
                        {
                            isBlocked = true;
                        }
                    }
                }
                else
                {
                    result = field.GetPlayer() == ArmyHexSprite.Army.Player;
                }
            }
        }

        return result;
    }

    // MoveT.PAS:2279
    public virtual MoveStatus ExecuteMove()
    {
        if (Mode.Contains(ArmyMoveModes.BuildRoads))
        {
            _ = ConstructRoad(field: GetMapField(Path[MoveIndex].Location), player: ArmyHexSprite.Army.Player);
        }

        MoveIndex -= 1;
        MapField field = GetMapField(Path[MoveIndex].Location);
        PathStep step = Path[MoveIndex];
        _ = ArmyHexSprite.MoveTo(field, step.MoveCost);
        if (field.FindChildIndex(ArmyHexSprite) != -1)
        {
            int direction = GetDirection(MoveIndex + 1);
            if (direction == 0)
            {
                direction = GetHexDirection(MoveIndex + 1);
            }

            if (direction is > 0 and <= 6)
            {
                ArmyHexSprite.SetDirection(direction.TruncateToByte());
            }
            else
            {
                ArmyHexSprite.SetDirection(0);
            }

            if (Mode.Contains(ArmyMoveModes.BuildRoads))
            {
                _ = ConstructRoad(ArmyHexSprite.Army.Player, field);
            }

            return ProcessMove();
        }
        else
        {
            ArmyHexSprite = null;
            return MoveStatus.Done;
        }
    }

    // MoveT.PAS:2108
    public virtual bool Setup(ArmyHexSprite armyHexSprite, int selection, MovePath path, ArmyMoveModes mode)
    {
        Path.Clear();
        int firstStepIndex = path.MovePointsToPosition(armyHexSprite.Army.MovePoints(selection));
        int lastStepIndex = path.Count - 1;
        if (lastStepIndex > firstStepIndex)
        {
            for (int i = firstStepIndex; i <= lastStepIndex; i++)
            {
                PathStep step = path[i];
                _ = Path.Add(step);
            }

            ArmyHexSprite = armyHexSprite;
            _player = armyHexSprite.Army.Player;
            Mode = mode;
            TargetPlayer = GetMapField(path[0].Location).GetPlayer();
            Target = new MapCoordinate(path[0].Location.X, path[0].Location.Y, path[0].Location.MapLevel);
            Selection = armyHexSprite.Army.ValidateSelection(selection);
            for (int unitIndex = 0, last = armyHexSprite.Army.Units.Count - 1; unitIndex <= last; unitIndex++)
            {
                if (((1 << unitIndex) & selection) != 0)
                {
                    Troop? troop = armyHexSprite.Army.Units.GetUnit(unitIndex);
                    _unitIds.Add(troop.UnitId);
                }
            }

            Destination = new MapCoordinate(ArmyHexSprite.Army.Destination.X, ArmyHexSprite.Army.Destination.Y, ArmyHexSprite.Army.Destination.MapLevel);
            return true;
        }
        else
        {
            return false;
        }
    }

    // MoveT.PAS:2259
    public bool ObserveMove(int index)
    {
        bool isVisible = MoveVisible(index);
        bool result = isVisible && GetEngine().StrategicMap.ShowIndependentMoves && (GetEngine().StrategicMap.SeatedPlayer != ArmyHexSprite.Army.Player || GetEngine().StrategicMap.Players.GetPlayers((sbyte)(byte)PlayerIdExtensions.ToOriginal(GetEngine().StrategicMap.SeatedPlayer)).PlayerType != PlayerType.Human);
        if (result && GetEngine().StrategicMap.TokenManager.TokenExecutor.ExecutingTokenEvent is MultiMoveTokenEvent multiMove && multiMove.Simultaneous)
        {
            isVisible = this == multiMove.Events[0];
            return isVisible;
        }

        return result;
    }

    // MoveT.PAS:2269
    public bool MoveVisible(int index)
    {
        bool result;
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.SeatedPlayer is not null)
        {
            PathStep stepForLevel = Path[index];
            PathStep stepForY = Path[index];
            PathStep stepForX = Path[index];
            result = strategicMap.Visible(stepForX.Location.X, stepForY.Location.Y, L: stepForLevel.Location.MapLevel, radius: 0);
            if (result && ArmyHexSprite.Army.Status.Contains(ArmyStatuses.FullyConcealed))
            {
                return false;
            }
        }
        else
        {
            return false;
        }

        return result;
    }

    // MoveT.PAS:2075
    public ArmyHexSprite? GetNoneMovingArmyHexSprite(MapField field)
    {
        for (int i = field.Count - 1; i >= 0; i--)
        {
            HexSprite? sprite = field.HexSpriteList[i];
            // The list holds every hex sprite on the field. Only ArmyHexSprite registers 131607.
            if (sprite is ArmyHexSprite armyHexSprite && sprite.Owner == field)
            {
                if (!armyHexSprite.Army.Mode.Contains(ArmyModes.Moving))
                {
                    return armyHexSprite;
                }
            }
        }
        return null;
    }

    // AoWAb.PAS:5704
    private static bool ConstructRoad(PlayerId? player, MapField field)
    {
        if (!AbilityRules.CanConstructRoad(player, field))
        {
            return false;
        }

        GameEngine engine = field.GetEngine();
        StrategicMap map = engine.StrategicMap;
        map.ClearTerrain(field.HexX, field.HexY, L: field.HexLevel, radius: 0, terrainType: -1);
        if (engine.GamePack.RoadControl.Place(map.MapContainer, field.HexX, field.HexY, L: field.HexLevel, terrainType: field.TerrainNumber) is null)
        {
            throw new InvalidOperationException("Build Road Failure");
        }

        Player owner = map.Players.GetPlayers(player);
        owner.SetGems(owner.Gems - 10);
        return true;
    }
}
