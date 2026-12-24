// Translated from AoWE.pas.
using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.CompilerServices;
using Aow.Engine.Nodes;
using Aow.Game.AI.Groups;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;

namespace Aow.Game.Units;

// { Interface declaration run owned by P2. }
// mode, road builder ID, selected graphics references, ignore next mouse-down
public sealed class SelectedArmy(EngineObject creator) : MoveSelector(creator)
{

    private SelectedArmyMode _mode;
    private int _roadBuilderId;
    private readonly List<int> _selectedUnitGraphics = [];

    public bool IgnoreMouseDown { get; set; }

    // Army.PAS:3573
    public override void Dispose()
    {
        ResetSelectedUnitGraphics();
        base.Dispose();
    }

    // Army.PAS:3837
    public override void MouseDownEvent(object? sender, EventArgs e)
    {
        if (!IgnoreMouseDown)
        {
            ArmyHexSprite? armyHexSprite;
            int index;
            if (Creator.GetEngine().StrategicMap.Mouse.Shift.Contains(ShiftStates.Shift))
            {
                if (MoveSettingsList.Count == 1 && MoveSettingsList.GetMoveSettings(0).Path.Count != 0)
                {
                    PathStep stepForLevel = MoveSettingsList.GetMoveSettings(0).Path[0];
                    PathStep stepForY = MoveSettingsList.GetMoveSettings(0).Path[0];
                    PathStep stepForX = MoveSettingsList.GetMoveSettings(0).Path[0];
                    if (!ValidMultiMoveSelection(Map.MapContainer.GetField(stepForX.Location.X, stepForY.Location.Y, stepForLevel.Location.MapLevel)))
                    {
                        return;
                    }
                }

                StrategicMap strategicMap = Creator.GetEngine().StrategicMap;
                // Off-map HexY == -1 skips GetField (docs/specs/deviations.md section 80).
                if (strategicMap.Mouse.HexX != -1 && strategicMap.Mouse.HexY != -1)
                {
                    int hexY = strategicMap.Mouse.HexY;
                    int hexX = strategicMap.Mouse.HexX;
                    armyHexSprite = strategicMap.MapContainer.GetField(hexX, hexY, strategicMap.ViewMapLevel).GetArmyHexSprite();
                    if (armyHexSprite is not null && armyHexSprite.Army.Player == strategicMap.SeatedPlayer)
                    {
                        index = MoveSettingsList.IndexOfMoveObject(armyHexSprite);
                        if (index == -1)
                        {
                            _ = AddMoveArmy(armyHexSprite, selection: 255);
                            Update();
                            Creator.GetEngine().StrategicMap.Selection.SelectLocationHexSprite(armyHexSprite);
                            SetCurrentMove(-1);
                            NormalizeSelection();
                        }
                        else
                        {
                            armyHexSprite.Unselect();
                            DeleteMoveObject(index);
                            if (MoveSettingsList.Count == 1)
                            {
                                SetCurrentMove(0);
                            }

                            NormalizeSelection();
                        }
                    }
                }
            }
            else
            {
                StrategicMap engineStrategicMap = Creator.GetEngine().StrategicMap;
                if (engineStrategicMap.Mouse.Shift.Contains(ShiftStates.Ctrl))
                {
                    // Off-map HexY == -1 skips GetField (docs/specs/deviations.md section 80).
                    if (MoveSettingsList.Count > 1 && engineStrategicMap.Mouse.HexX != -1 && engineStrategicMap.Mouse.HexY != -1)
                    {
                        int hexY = engineStrategicMap.Mouse.HexY;
                        int hexX = engineStrategicMap.Mouse.HexX;
                        armyHexSprite = engineStrategicMap.MapContainer.GetField(hexX, hexY, engineStrategicMap.ViewMapLevel).GetArmyHexSprite();
                        if (armyHexSprite is not null && armyHexSprite.Army.Player == engineStrategicMap.SeatedPlayer)
                        {
                            index = MoveSettingsList.IndexOfMoveObject(armyHexSprite);
                            if (index != -1)
                            {
                                if (index != CurrentMove)
                                {
                                    SetCurrentMove(index);
                                    Update();
                                }
                                else
                                {
                                    SetCurrentMove(-1);
                                }
                            }
                        }
                    }
                }
                else
                {
                    StrategicMap mouseStrategicMap = Creator.GetEngine().StrategicMap;
                    if (mouseStrategicMap.Mouse.Capture != mouseStrategicMap.TargetSelection && (mouseStrategicMap.Mouse.Capture != this || Map.Mouse.Button == MouseButton.Right))
                    {
                        Unselect();
                    }
                    else
                    {
                        StrategicMap creatorStrategicMap = Creator.GetEngine().StrategicMap;
                        if (creatorStrategicMap.Mouse.Capture == this && creatorStrategicMap.Mouse.Button == MouseButton.Left)
                        {
                            int hexY = Map.Mouse.HexY;
                            SelectPath(Map.Mouse.HexX.TruncateToSByte(), hexY.TruncateToSByte(), mapLevel: Map.ViewMapLevel.TruncateToSByte());
                        }
                    }
                }
            }
        }
        else
        {
            IgnoreMouseDown = false;
        }
    }

    // Army.PAS:3751
    public override void CalculateMovePath(int index, int x, int y, int mapLevel)
    {
        EndRoadModeIfBuilderGone();
        if (x != -1)
        {
            MoveSettings settings = MoveSettingsList.GetMoveSettings(index);
            ArmyHexSprite armyHexSprite = (ArmyHexSprite)settings.MoveObject!;
            settings.PathMovePoints = 0;
            MoveControlSettings.Reset();
            int hexLevel = armyHexSprite.HexLevel;
            int hexY = armyHexSprite.HexY;
            int hexX = armyHexSprite.HexX;
            MoveControlSettings.SetSourcePosition(hexX, hexY, hexLevel);
            MoveControlSettings.Player = armyHexSprite.Army.Player;
            MoveControlSettings.ArmyHexSprite = armyHexSprite;
            MoveControlSettings.SetDestinationPosition(x, y, mapLevel);
            MoveControlSettings.Units.AddUnits(armyHexSprite.Army.Units, selection: settings.Selection.TruncateToByte());
            StrategicMap strategicMap = Creator.GetEngine().StrategicMap;
            if (strategicMap.ExplorationEnabled)
            {
                MoveControlSettings.Mode |= MoveModes.ExploredTerrainOnly;
            }

            _ = MoveControlSettings.MovePointTable;
            MovePointTable movePointTable = armyHexSprite.Army.CreateMovePointTable(settings.Selection.TruncateToByte());
            MoveControlSettings.MovePointTable = movePointTable;
            strategicMap.MoveControl.ProcessMove(MoveControlSettings);
            if (MoveControlSettings.Path.Count != 0)
            {
                settings.Path.Assign(MoveControlSettings.Path);
                settings.PathMovePoints = settings.Path.PositionToMovePoints(0);
                PathStep stepForLevel = settings.Path[0];
                PathStep stepForY = settings.Path[0];
                PathStep stepForX = settings.Path[0];
                armyHexSprite.Army.SetDestinationPosition(stepForX.Location.X, stepForY.Location.Y, mapLevel: stepForLevel.Location.MapLevel);
                MoveControlSettings.Path.Clear();
                if (_mode == SelectedArmyMode.BuildRoads)
                {
                    if (settings.MovePoints < settings.PathMovePoints)
                    {
                        settings.Path.Clear();
                        string armyNotEnoughMovePoints = AbilityRules.TranslateResourceString(Creator.GetEngine(), S: s_armyNotEnoughMovePointsText);
                        Creator.GetEngine().StrategicMap.ShowMessage(armyNotEnoughMovePoints);
                    }
                    else
                    {
                        if (settings.Path.Count != 0)
                        {
                            int roadConstructionCost = AbilityRules.RoadConstructionCost(ArmyHexSprite!.Army.Player, settings.Path, settings.MovePoints, engine: Creator.GetEngine());
                            string format = AbilityRules.Format(AbilityRules.TranslateResourceString(Creator.GetEngine(), S: s_armyRoadConstructionCostFormat), arguments: [roadConstructionCost.ToString(CultureInfo.InvariantCulture)]);
                            Creator.GetEngine().StrategicMap.ShowMessage(format);
                        }
                    }
                }
            }
            else
            {
                MoveSettingsList.GetMoveSettings(index).Path.Clear();
                armyHexSprite.Army.ResetDestinationPosition();
            }
        }
    }

    // Army.PAS:3580
    public override void SetCurrentMove(int moveIndex)
    {
        if (CurrentMove != -1 && ArmyHexSprite is not null)
        {
            ArmyHexSprite armyHexSprite = ArmyHexSprite;
            Creator.GetEngine().StrategicMap.Selection.TriggerDeselectEvent(armyHexSprite);
        }

        CurrentMove = moveIndex;
        if (CurrentMove != -1 && ArmyHexSprite is not null)
        {
            ArmyHexSprite armyHexSprite = ArmyHexSprite;
            Creator.GetEngine().StrategicMap.Selection.TriggerSelectEvent(armyHexSprite);
        }

        UpdateSelectedUnitGraphics();
    }

    // Road building ends when the builder army stops being the one current army. It
    // never passes to another army.
    protected override void NormalizeSelection()
    {
        base.NormalizeSelection();
        EndRoadModeIfBuilderGone();
    }

    private bool IsRoadBuilderCurrent()
        => MoveSettingsList.Count == 1 && ArmyHexSprite is not null && ArmyHexSprite.Army.Units.IndexOfId(_roadBuilderId) != -1;

    // No unit change reaches this selector, so the road test also runs where road mode
    // is used. A troop that leaves a living army ends road building there.
    private void EndRoadModeIfBuilderGone()
    {
        if (_mode == SelectedArmyMode.BuildRoads && !IsRoadBuilderCurrent())
        {
            _mode = SelectedArmyMode.Default;
        }
    }

    // Army.PAS:3795
    public override void SelectPath(int x, int y, int mapLevel)
    {
        if (ArmyHexSprite is not null && ArmyHexSprite.HexX == Creator.GetEngine().StrategicMap.Mouse.HexX && ArmyHexSprite.HexY == Creator.GetEngine().StrategicMap.Mouse.HexY && ArmyHexSprite.HexLevel == Creator.GetEngine().StrategicMap.ViewMapLevel)
        {
            int hexLevel = ArmyHexSprite.HexLevel;
            int hexY = ArmyHexSprite.HexY;
            int hexX = ArmyHexSprite.HexX;
            Creator.GetEngine().StrategicMap.Selection.SelectLocationHex(hexX, hexY, hexLevel);
        }
        else
        {
            if (MoveSettingsList.Count > 1 && CurrentMove == -1)
            {
                bool isSamePath = true;
                int moveIndex = MoveSettingsList.Count;
                while (isSamePath && moveIndex != 0)
                {
                    moveIndex -= 1;
                    MoveSettings settings = MoveSettingsList.GetMoveSettings(moveIndex);
                    isSamePath = settings.Path.Count != 0 && settings.Path[0].Location.X == x && settings.Path[0].Location.Y == y && settings.Path[0].Location.MapLevel == mapLevel;
                }

                if (!isSamePath)
                {
                    // Off-map y == -1 skips GetField (docs/specs/deviations.md section 80).
                    if (x != -1 && y != -1)
                    {
                        if (ValidateSelection(Map.MapContainer.GetField(x, y, mapLevel)))
                        {
                            moveIndex = 0;
                            int last = MoveSettingsList.Count - 1;
                            for (; moveIndex <= last; moveIndex += 1)
                            {
                                CalculateMovePath(moveIndex, x, y, mapLevel);
                            }
                        }
                        else
                        {
                            moveIndex = 0;
                            int last = MoveSettingsList.Count - 1;
                            for (; moveIndex <= last; moveIndex += 1)
                            {
                                MoveSettingsList.GetMoveSettings(moveIndex).Path.Clear();
                            }
                        }
                    }
                }
                else
                {
                    ExecuteMove();
                }
            }
            else
            {
                base.SelectPath(x, y, mapLevel);
            }
        }
    }

    // Army.PAS:3831
    public override void Unselect()
    {
        base.Unselect();
        Select(null);
    }

    // Army.PAS:3742
    public override bool ValidateSelection(MapField field)
    {
        EndRoadModeIfBuilderGone();
        bool result = MoveSettingsList.Count > 1 ? ValidMultiMoveSelection(field) : base.ValidateSelection(field);
        if (_mode == SelectedArmyMode.BuildRoads)
        {
            if (field.GetPlayer() is not null && field.GetPlayer() != ArmyHexSprite!.Army.Player)
            {
                return false;
            }
        }

        return result;
    }

    // Army.PAS:3904
    public override void ExecuteMove()
    {
        EndRoadModeIfBuilderGone();
        if (MoveSettingsList.Count == 1)
        {
            MoveSettings moveSettings = MoveSettingsList.GetMoveSettings(CurrentMove);
            if (moveSettings.Path.Count > 1 && ArmyHexSprite is not null)
            {
                ArmyHexSprite armyHexSprite = ArmyHexSprite;
                PathStep stepForLevel = moveSettings.Path[0];
                PathStep stepForY = moveSettings.Path[0];
                PathStep stepForX = moveSettings.Path[0];
                MapField field = Creator.GetEngine().StrategicMap.MapContainer.GetField(stepForX.Location.X, stepForY.Location.Y, stepForLevel.Location.MapLevel);
                bool canEnter = field.GetMoveAction(armyHexSprite.Army.Player) != MoveAction.Attack || PlayerIdExtensions.ToOriginal(field.GetPlayer()) <= 0;
                if (!canEnter)
                {
                    sbyte fieldPlayerNumber = (sbyte)PlayerIdExtensions.ToOriginal(field.GetPlayer());
                    DiplomaticRelation diplomaticRelation = Creator.GetEngine().StrategicMap.Players.GetDiplomaticRelation(armyHexSprite.Army.Player, otherPlayer: PlayerId.FromOriginal(fieldPlayerNumber));
                    canEnter = diplomaticRelation is DiplomaticRelation.War or DiplomaticRelation.Unknown;
                }

                if (canEnter)
                {
                    if (_mode == SelectedArmyMode.BuildRoads)
                    {
                        int cost = AbilityRules.RoadConstructionCost(armyHexSprite.Army.Player, moveSettings.Path, moveSettings.MovePoints, engine: Creator.GetEngine());
                        if (cost <= Creator.GetEngine().StrategicMap.Players.GetPlayers(armyHexSprite.Army.Player).Gems)
                        {
                            if (ArmyHexSprite.MoveArmy(armyHexSprite, Selection, moveSettings.Path, mode: ArmyMoveModes.SelectEndLocation | ArmyMoveModes.BuildRoads, force: false))
                            {
                                moveSettings.Path.Clear();
                                StrategicMap strategicMap = Creator.GetEngine().StrategicMap;
                                if (strategicMap.Status.Contains(HexSpriteMapStatuses.Editting))
                                {
                                    strategicMap.Selection.UnselectLocation();
                                }

                                DeactivateMoveSelection();
                            }
                        }
                        else
                        {
                            string notEnoughGold = AbilityRules.TranslateResourceString(Creator.GetEngine(), S: GameText.NotEnoughGoldText);
                            Creator.GetEngine().StrategicMap.ShowWarning(notEnoughGold);
                        }
                    }
                    else
                    {
                        PathStep nextStepForLevel = moveSettings.Path[0];
                        PathStep nextStepForY = moveSettings.Path[0];
                        PathStep nextStepForX = moveSettings.Path[0];
                        armyHexSprite.Army.SetDestinationPosition(nextStepForX.Location.X, nextStepForY.Location.Y, mapLevel: nextStepForLevel.Location.MapLevel);
                        if (ArmyHexSprite.MoveArmy(armyHexSprite, Selection, moveSettings.Path))
                        {
                            int movePoints = armyHexSprite.Army.MovePoints(255);
                            if (moveSettings.Path.MovePointsToPosition(movePoints) > 0)
                            {
                                Army army = armyHexSprite.Army;
                                army.UserMode |= ArmyUserModes.TurnDone;
                            }

                            moveSettings.Path.Clear();
                            StrategicMap engineStrategicMap = Creator.GetEngine().StrategicMap;
                            if (engineStrategicMap.Status.Contains(HexSpriteMapStatuses.Editting))
                            {
                                engineStrategicMap.Selection.UnselectLocation();
                            }

                            DeactivateMoveSelection();
                        }
                    }
                }
                else
                {
                    if (field.FogCount != 0 || !Creator.GetEngine().StrategicMap.FogEnabled)
                    {
                        sbyte fieldPlayerNumber = (sbyte)PlayerIdExtensions.ToOriginal(field.GetPlayer());
                        Player fieldPlayer = Creator.GetEngine().StrategicMap.Players.GetPlayers(fieldPlayerNumber);
                        string raceNamesPlural = AbilityRules.TranslateResourceString(Creator.GetEngine(), S: GameTables.RaceNamesPluralTexts[fieldPlayer.PlayerRace]);
                        string format = AbilityRules.Format(AbilityRules.TranslateResourceString(Creator.GetEngine(), S: GameText.NoWarDeclaredFormat), arguments: [raceNamesPlural]);
                        Creator.GetEngine().StrategicMap.ShowMessage(format);
                    }
                }
            }
        }
        else
        {
            if (MoveSettingsList.Count > 1 && ExecuteMultiArmyMove(MoveSettingsList))
            {
                for (int i = 0, last = MoveSettingsList.Count - 1; i <= last; i++)
                {
                    MoveSettings moveSettings = MoveSettingsList.GetMoveSettings(i);
                    PathStep stepForLevel = moveSettings.Path[0];
                    PathStep stepForY = moveSettings.Path[0];
                    PathStep stepForX = moveSettings.Path[0];
                    ((ArmyHexSprite)moveSettings.MoveObject!).Army.SetDestinationPosition(stepForX.Location.X, stepForY.Location.Y, mapLevel: stepForLevel.Location.MapLevel);
                    moveSettings.Path.Clear();
                }

                Deactivate();
                Creator.GetEngine().StrategicMap.Selection.UnselectLocation();
                Clear();
            }
        }
    }

    // Army.PAS:4007
    public override void Deactivate()
    {
        base.Deactivate();
        _mode = SelectedArmyMode.Default;
    }

    // Army.PAS:3642
    public override void ShowMovePaths(in LockedSurface surface)
    {
        if (this == Creator.GetEngine().StrategicMap.Mouse.Capture)
        {
            base.ShowMovePaths(surface);
        }
    }

    // Army.PAS:3590
    public int AddMoveArmy(ArmyHexSprite armyHexSprite, int selection)
    {
        int index = AddMoveObject(armyHexSprite);
        MoveSettingsList.GetMoveSettings(index).Selection = selection;
        int movePoints = armyHexSprite.Army.MovePoints(selection);
        MoveSettingsList.GetMoveSettings(index).MovePoints = movePoints;
        int moves = armyHexSprite.Army.Moves(selection);
        MoveSettingsList.GetMoveSettings(index).Moves = moves;
        return index;
    }

    // Army.PAS:3600
    public ArmyHexSprite? ArmyHexSprite => CurrentMove != -1 ? MoveSettingsList.GetMoveSettings(CurrentMove).MoveObject as ArmyHexSprite : null;

    // Army.PAS:3607
    public int Selection => CurrentMove != -1 ? MoveSettingsList.GetMoveSettings(CurrentMove).Selection.TruncateToByte() : 0;

    // Army.PAS:3614
    public void SetSelection(int selection)
    {
        EndRoadModeIfBuilderGone();
        if (CurrentMove != -1)
        {
            selection = ArmyHexSprite!.Army.ValidateMoveSelection(selection).TruncateToByte();
            if (_mode == SelectedArmyMode.BuildRoads)
            {
                selection = (selection | (1 << ArmyHexSprite.Army.Units.IndexOfId(_roadBuilderId))).TruncateToByte();
            }

            if (selection != 0)
            {
                MoveSettingsList.GetMoveSettings(CurrentMove).Selection = selection;
                int points = ArmyHexSprite.Army.MovePoints(selection);
                MoveSettingsList.GetMoveSettings(CurrentMove).MovePoints = points;
                int moves = ArmyHexSprite.Army.Moves(selection);
                MoveSettingsList.GetMoveSettings(CurrentMove).Moves = moves;
            }

            // { Store the signed move count directly. }
            Update();
        }
    }

    // Army.PAS:3634
    public MoveTypes GetMoveTypes()
    {
        if (CurrentMove != -1)
        {
            MoveSettings moveSettings = MoveSettingsList.GetMoveSettings(CurrentMove);
            return ((ArmyHexSprite)MoveSettingsList.GetMoveSettings(CurrentMove).MoveObject!).Army.MoveTypes(moveSettings.Selection.TruncateToByte());
        }
        else
        {
            return MoveTypes.None;
        }
    }

    // Army.PAS:3647
    public void ResetSelectedUnitGraphics()
    {
        for (int i = _selectedUnitGraphics.Count - 1; i >= 0; i--)
        {
            int graphicsIndex = _selectedUnitGraphics[i];
            _ = Creator.GetEngine().GamePack.UnitGraphicsResources.GetUnitGraphicsResource(graphicsIndex).Release();
            _selectedUnitGraphics.RemoveAt(i);
        }
    }

    // Army.PAS:3657
    public void UpdateSelectedUnitGraphics()
    {
        List<int> list = [];
        if (ArmyHexSprite is not null)
        {
            for (int i = 0, last = ArmyHexSprite.Army.Units.Count - 1; i <= last; i++)
            {
                int index = ArmyHexSprite.Army.Units.GetUnit(i).UnitGraphicsResourceIndex;
                list.Add(index);
                _ = Creator.GetEngine().GamePack.UnitGraphicsResources.GetUnitGraphicsResource(index).AddRef();
            }
        }

        ResetSelectedUnitGraphics();
        _selectedUnitGraphics.Clear();
        _selectedUnitGraphics.AddRange(list);
    }

    // Army.PAS:3673
    public void OnDestroyArmy(object? sender, ArmyEventArgs e)
    {
        if (Status.Contains(MoveSelectorStatuses.Activated))
        {
            if (e.Army is not null)
            {
                // The sprite can already be off its field when the army dies, so the
                // entry leaves by the army it holds, not by a field lookup.
                int index = -1;
                for (int i = 0, last = MoveSettingsList.Count - 1; i <= last; i++)
                {
                    if ((MoveSettingsList.GetMoveSettings(i).MoveObject as ArmyHexSprite)?.Army == e.Army)
                    {
                        index = i;
                        break;
                    }
                }

                if (index != -1)
                {
                    DeleteMoveObject(index);
                    NormalizeSelection();
                }
            }
            else
            {
                Deactivate();
            }
        }
    }

    // Army.PAS:3685
    public void RectangleSelectEvent(object? sender, EventArgs e)
    {
        ArmyHSList armies = new(null)
        {
            Holder = Creator.CreationHolder()
        };
        Rect selectionRectangle = ((GameMapMouse)sender!).SelectionRectangle;
        StrategicMap strategicMap = Creator.GetEngine().StrategicMap;
        MapLevel level = strategicMap.MapContainer.GetMapLevel(strategicMap.ViewMapLevel);
        HexGeometry.PixelToHex(selectionRectangle.Left, vertical: selectionRectangle.Top, out int leftHexX, out int topHexY);
        HexGeometry.PixelToHex(selectionRectangle.Right, vertical: selectionRectangle.Bottom, out int rightHexX, out int bottomHexY);
        for (int x = leftHexX - 1, last = rightHexX + 1; x <= last; x++)
        {
            for (int y = topHexY - 1, lastY = bottomHexY + 1; y <= lastY; y++)
            {
                HexGeometry.HexToPixel(x, y, out int pixelX, out int pixelY);
                pixelX += 16;
                pixelY += 16;
                if (x >= 0 && x < level.Width && y > 0 && y < level.Height && pixelX >= selectionRectangle.Left && pixelX < selectionRectangle.Right && pixelY >= selectionRectangle.Top && pixelY < selectionRectangle.Bottom)
                {
                    ArmyHexSprite? armyHexSprite = level.GetField(x, y).GetArmyHexSprite();
                    if (armyHexSprite is not null && armyHexSprite.Army.Player == Creator.GetEngine().StrategicMap.SeatedPlayer)
                    {
                        _ = armies.AddChild(armyHexSprite);
                    }
                }
            }
        }

        if (armies.Count != 0)
        {
            Clear();
            Creator.GetEngine().StrategicMap.Selection.UnselectLocation();
            for (int i = 0, last = armies.Count - 1; i <= last; i++)
            {
                _ = AddMoveArmy(armies[i], selection: 255);
                ArmyHexSprite armyHexSprite = armies[i];
                Creator.GetEngine().StrategicMap.Selection.SelectLocationHexSprite(armyHexSprite);
            }

            if (armies.Count == 1)
            {
                SetCurrentMove(0);
            }
            else
            {
                SetCurrentMove(-1);
            }

            Update();
        }

        armies.Dispose();
    }

    // Army.PAS:3731
    public bool ValidMultiMoveSelection(MapField field)
    {
        sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(field.GetPlayer());
        bool isValid = playerNumber == -1 || playerNumber == PlayerIdExtensions.ToOriginal(Creator.GetEngine().StrategicMap.SeatedPlayer);
        ArmyHexSprite? armyHexSprite = field.GetArmyHexSprite();
        if (armyHexSprite is not null)
        {
            isValid = isValid && armyHexSprite.Army.Transporter(255) is null;
        }

        return isValid && _mode != SelectedArmyMode.BuildRoads;
    }

    // Army.PAS:4002
    public void ActivateMoveSelection() => Activate(Creator.GetEngine().StrategicMap);

    // Army.PAS:4013
    public void DeactivateMoveSelection() => Deactivate();

    // Army.PAS:4018
    public void Update()
    {
        UpdateSelectedUnitGraphics();
        if (ArmyHexSprite is not null)
        {
            int selection = Selection;
            _ = MoveControlSettings.MovePointTable;
            MovePointTable movePointTable = ArmyHexSprite.Army.CreateMovePointTable(selection);
            MoveControlSettings.MovePointTable = movePointTable;
        }

        ArmyHexSprite? armyHexSprite;
        for (int i = 0, last = MoveSettingsList.Count - 1; i <= last; i++)
        {
            int armySelection = MoveSettingsList.GetMoveSettings(i).Selection.TruncateToByte();
            armyHexSprite = (ArmyHexSprite)MoveSettingsList.GetMoveSettings(i).MoveObject!;
            int movePoints = armyHexSprite.Army.MovePoints(armySelection);
            MoveSettingsList.GetMoveSettings(i).MovePoints = movePoints;
            int moves = armyHexSprite.Army.Moves(armySelection);
            MoveSettingsList.GetMoveSettings(i).Moves = moves;
        }

        if (Status.Contains(MoveSelectorStatuses.Activated))
        {
            for (int i = 0, last = MoveSettingsList.Count - 1; i <= last; i++)
            {
                armyHexSprite = (ArmyHexSprite)MoveSettingsList.GetMoveSettings(i).MoveObject!;
                StrategicMap strategicMap = Creator.GetEngine().StrategicMap;
                if (armyHexSprite.Army.Player == strategicMap.SeatedPlayer)
                {
                    if (armyHexSprite.Army.Destination.X is not -1 and not 0)
                    {
                        Army army = armyHexSprite.Army;
                        MapField field = strategicMap.MapContainer.GetField(army.Destination.X, army.Destination.Y, army.Destination.MapLevel);
                        if (ValidateSelection(field))
                        {
                            CalculateMovePath(i, army.Destination.X, army.Destination.Y, mapLevel: army.Destination.MapLevel);
                        }
                        else
                        {
                            armyHexSprite.Army.ResetDestinationPosition();
                        }
                    }
                    else
                    {
                        if (MoveSettingsList.GetMoveSettings(i).Path.Count != 0)
                        {
                            PathStep step = MoveSettingsList.GetMoveSettings(i).Path[0];
                            CalculateMovePath(i, step.Location.X, step.Location.Y, mapLevel: step.Location.MapLevel);
                        }
                    }
                }
            }
        }

        UpdateMoveCursor();
    }

    // Army.PAS:4063
    public void OutputGroupInfo()
    {
        for (int i = 0, last = ArmyHexSprite!.Army.Units.Count - 1; i <= last; i++)
        {
            string text = $"{ArmyHexSprite.Army.Units.GetUnit(i).GetName()}(ID:{ArmyHexSprite.Army.Units.GetUnit(i).UnitId.ToString(CultureInfo.InvariantCulture)})";
            AIGroup? group = ArmyHexSprite.Army.Units.GetUnit(i).Group;
            if (group is not null)
            {
                GroupBehavior behavior = group.GroupClass.Behavior;
                MapCoordinate target = group.TargetLocation ?? MapCoordinate.None;
                text = $"{text}{s_groupBehaviorTexts[(int)behavior]}(GID:{group.GroupId.ToString(CultureInfo.InvariantCulture)}/Target:{((int)target.X).ToString(CultureInfo.InvariantCulture)},{((int)target.Y).ToString(CultureInfo.InvariantCulture)},{((int)target.MapLevel).ToString(CultureInfo.InvariantCulture)}/Budget:{group.GoldBudget.ToString(CultureInfo.InvariantCulture)}/MP:{group.TargetMovePoints.ToString(CultureInfo.InvariantCulture)})";
                if (group.TargetType == AIGroupTargetStatus.Setup)
                {
                    text += "-setup";
                }
                else
                {
                    if (group.TargetType == AIGroupTargetStatus.Execute)
                    {
                        text += "-execute";
                    }
                }

                Troop troop = ArmyHexSprite.Army.Units.GetUnit(i);
                if (group.Leader == troop)
                {
                    text += "/Leader";
                }
            }

            Creator.GetEngine().OutputDebugString(text);
        }

        // Army.PAS:4087. AoWEPACK.dpl 0x55793AA8 holds 0x0100 (Wall), masked out of AllDamageTypes (0x03FF).
        int strengthMax = ArmyHexSprite.Army.Units.GetStrengthMax(AbilityRules.AllDamageTypes & ~DamageTypes.Wall);
        Creator.GetEngine().OutputDebugString($"Army strength: {strengthMax.ToString(CultureInfo.InvariantCulture)}");
    }

    // Army.PAS:4090
    public void SetArmyHexSprite(ArmyHexSprite? armyHexSprite)
    {
        if (armyHexSprite != ArmyHexSprite && !Creator.GetEngine().StrategicMap.Status.Contains(HexSpriteMapStatuses.Editting) && MoveSettingsList.Count <= 1)
        {
            Clear();
            IgnoreMouseDown = false;
            _mode = SelectedArmyMode.Default;
            if (armyHexSprite is not null)
            {
                if (armyHexSprite.Army.Player == Creator.GetEngine().StrategicMap.SeatedPlayer)
                {
                    ActivateMoveSelection();
                }

                _ = AddMoveArmy(armyHexSprite, selection: 255);
                CurrentMove = 0;
                Update();
            }
            else
            {
                DeactivateMoveSelection();
                ResetSelectedUnitGraphics();
            }

            if (ArmyHexSprite is not null && Creator.GetEngine().Registry.GetDebugMode())
            {
                OutputGroupInfo();
            }
        }
    }

    // Army.PAS:4114
    public void Select(ArmyHexSprite? armyHexSprite)
    {
        Creator.GetEngine().StrategicMap.Selection.UnselectLocation();
        if (armyHexSprite is not null)
        {
            Creator.GetEngine().StrategicMap.Selection.SelectLocationHexSprite(armyHexSprite);
        }
    }

    // Army.PAS:4120
    public void SelectBuildRoad(Troop troop)
    {
        CustomNode? army = troop.Owner;
        if (army is Army)
        {
            ArmyHexSprite? armyHexSprite = troop.ArmyOwner!.GetArmyHexSprite();
            if (armyHexSprite is null || armyHexSprite.Army.Player != Creator.GetEngine().StrategicMap.SeatedPlayer)
            {
                return;
            }

            armyHexSprite.Army.ResetDestinationPosition();
            DeleteMoves();
            if (!Status.Contains(MoveSelectorStatuses.Activated))
            {
                ActivateMoveSelection();
            }

            _ = AddMoveArmy(armyHexSprite, selection: 255);
            CurrentMove = 0;
            Creator.GetEngine().StrategicMap.Selection.UnselectLocation();
            Creator.GetEngine().StrategicMap.Selection.SelectLocationHexSprite(armyHexSprite);
            Update();
            string selectRoadConstructionPath = AbilityRules.TranslateResourceString(Creator.GetEngine(), S: s_selectRoadConstructionPathText);
            Creator.GetEngine().StrategicMap.ShowMessage(selectRoadConstructionPath);
            _roadBuilderId = troop.UnitId;
            _mode = SelectedArmyMode.BuildRoads;
            NormalizeSelection();
        }
    }

    // Army.PAS:4146
    public void Center()
    {
        if (ArmyHexSprite is not null)
        {
            StrategicMap hexSpriteMap = Creator.GetEngine().StrategicMap;
            int hexLevel = ArmyHexSprite.HexLevel;
            int hexY = ArmyHexSprite.HexY;
            hexSpriteMap.CenterViewTo(ArmyHexSprite.HexX, hexY, hexLevel);
        }
    }

    // Army.PAS:4153
    public void TurnDone()
    {
        if (ArmyHexSprite is not null && ArmyHexSprite.Army.Player == Creator.GetEngine().StrategicMap.SeatedPlayer)
        {
            ArmyHexSprite armyHexSprite = ArmyHexSprite;
            ArmyHexSprite.Army.UserMode = armyHexSprite.Army.UserMode | ArmyUserModes.TurnDone;
            _ = Creator.GetEngine().StrategicMap.SelectNextArmy();
        }
    }

    // Army.PAS:4162
    public void ToggleGuard()
    {
        ArmyHexSprite? armyHexSprite = ArmyHexSprite;
        if (armyHexSprite is not null && armyHexSprite.Army.Player == Creator.GetEngine().StrategicMap.SeatedPlayer)
        {
            Army army = armyHexSprite.Army;
            if (armyHexSprite.Army.UserMode.Contains(ArmyUserModes.Guard))
            {
                army.UserMode = armyHexSprite.Army.UserMode & ~ArmyUserModes.Guard;
                army.Update();
            }
            else
            {
                army.UserMode = armyHexSprite.Army.UserMode | ArmyUserModes.Guard;
                _ = Creator.GetEngine().StrategicMap.SelectNextArmy();
            }
        }
    }

    // Army.PAS:3970
    public override void UpdateMoveCursor()
    {
        StrategicMap map = Creator.GetEngine().StrategicMap;
        HexSpriteMapMouse mouse = map.Mouse;
        if (mouse.HexX == -1 || mouse.HexY == -1 || mouse.Capture != this)
        {
            return;
        }

        MapField field = map.MapContainer.GetField(mouse.HexX, mouse.HexY, map.ViewMapLevel);
        bool isVisible = !map.FogEnabled || field.FogCount != 0;
        mouse.CursorMode = CurrentMove != -1 && (!map.ExplorationEnabled || field.GetExplored(map.SeatedPlayer)) && isVisible
            ? (field.GetMoveAction(ArmyHexSprite!.Army.Player) switch
            {
                MoveAction.Attack => 258,
                MoveAction.Negotiate => 259,
                MoveAction.Normal or MoveAction.Combine or _ => 256
            })
            : MoveSettingsList.Count <= 1 ? 256 : 0;

        if (mouse.CursorMode != 256)
        {
            return;
        }

        MoveTypes types = GetMoveTypes();
        if (types.Contains(MoveTypes.Walking))
        {
            mouse.Cursor = 64;
        }
        else if (types.Contains(MoveTypes.Swimming))
        {
            mouse.Cursor = 66;
        }
        else if (types.Contains(MoveTypes.Flying))
        {
            mouse.Cursor = 68;
        }

        int cost = MoveControlSettings.MovePointTable.CostOf(field.TerrainNumber, overlayIndex: field.OverlayType.ToOriginal() - MovementTables.FirstOverlay);
        if (cost == 0 || (map.ExplorationEnabled && !field.GetExplored(map.SeatedPlayer)))
        {
            mouse.Cursor |= 1;
        }
    }

    // The original fills this table from resource strings in its package initialization (AoWEPACK.dpl InitResStrings table, slots 558E8154 to 558E819C).
    private static readonly ImmutableArray<string> s_groupBehaviorTexts = [GameText.NoneText, "Patrol", "Guard", "Guard Area", "Scout", "Refuge", "Raid", "Aggressive", "Defensive", GameText.FortifyText, "Suicidal", "Passive", GameText.UndefinedText, "Hunt", "Expand", "Scorch", GameTables.NormalText, "Skirmish", "Transport"];
    private static readonly string s_selectRoadConstructionPathText = "Select road construction path";
    private static readonly string s_armyNotEnoughMovePointsText = "Not enough move points";
    private static readonly string s_armyRoadConstructionCostFormat = "Constructing road will cost %s gold";

    private static bool ExecuteMultiArmyMove(MoveSettingsList moves)
    {
        bool canMove = moves.Count != 0;
        if (canMove)
        {
            MoveSettings moveSettings = moves.GetMoveSettings(0);
            canMove = moves.GetEngine().StrategicMap.TokenManager.PlayerReady(((ArmyHexSprite)moveSettings.MoveObject!).Army.Player);
        }
        bool isStarted = false;
        if (canMove)
        {
            MovePath movePath = [];
            MultiMoveTokenEvent multiMoveTokenEvent = RefCountedInitialization.Run(
                () => new MultiMoveTokenEvent(null)
                {
                    Simultaneous = false
                },
                initialize: built => built.Holder = moves);
            RefCountedInitialization.HandOffAndRelease(multiMoveTokenEvent, handOff: () =>
            {
                moves.CalculateMovePositions(ValidateMultiArmyMove);
                int moveIndex = 0;
                for (int lastMoveIndex = moves.Count - 1; moveIndex <= lastMoveIndex; moveIndex++)
                {
                    MoveSettings moveSettingsLocal = moves.GetMoveSettings(moveIndex);
                    if (moveSettingsLocal.MovePosition < moveSettingsLocal.Path.Count - 1)
                    {
                        movePath.Clear();
                        int stepIndex = moveSettingsLocal.MovePosition;
                        for (int lastStepIndex = moveSettingsLocal.Path.Count - 1; stepIndex <= lastStepIndex; stepIndex++)
                        {
                            _ = movePath.Add(moveSettingsLocal.Path[stepIndex]);
                        }
                        bool isArmyMoveReady = false;
                        ArmyDefaultMoveTokenEvent armyDefaultMoveTokenEvent = RefCountedInitialization.Run(
                            () => new ArmyDefaultMoveTokenEvent(null),
                            initialize: built =>
                            {
                                built.Holder = moves;
                                MapCoordinate locationForX = movePath[0].Location;
                                MapCoordinate locationForY = movePath[0].Location;
                                MapCoordinate locationForLevel = movePath[0].Location;
                                moves.GetEngine().OutputDebugString(string.Concat(new string[6]
                                {
                                "Moving to: ",
                                ((int)locationForX.X).ToString(CultureInfo.InvariantCulture),
                                ",",
                                ((int)locationForY.Y).ToString(CultureInfo.InvariantCulture),
                                ",",
                                ((int)locationForLevel.MapLevel).ToString(CultureInfo.InvariantCulture)
                                }));
                                isArmyMoveReady = built.Setup((ArmyHexSprite)moveSettingsLocal.MoveObject!, selection: moveSettingsLocal.Selection.TruncateToByte(), path: movePath, mode: ArmyMoveModes.None);
                            });
                        RefCountedInitialization.HandOffAndRelease(armyDefaultMoveTokenEvent, handOff: () =>
                        {
                            if (isArmyMoveReady)
                            {
                                multiMoveTokenEvent.Events.Add(armyDefaultMoveTokenEvent);
                            }
                        });
                    }
                }
                if (multiMoveTokenEvent.Events.Count != 0)
                {
                    MoveSettings firstMoveSettings = moves.GetMoveSettings(0);
                    moves.GetEngine().StrategicMap.TokenManager.GetTokenControl(((ArmyHexSprite)firstMoveSettings.MoveObject!).Army.Player).AddEvent(multiMoveTokenEvent);
                    isStarted = true;
                }
                else
                {
                    isStarted = false;
                }
            });
            movePath.Dispose();
        }
        else
        {
            isStarted = false;
        }
        return isStarted;
    }

    private static bool ValidateMultiArmyMove(MoveSettingsList moves, int index)
    {
        bool isValid = true;
        sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(((ArmyHexSprite)moves.GetMoveSettings(index).MoveObject!).Army.Player);
        MoveSettings moveSettings = moves.GetMoveSettings(index);
        int number = moveSettings.MovePosition;
        while (isValid && number != moveSettings.Path.Count)
        {
            MapCoordinate locationForLevel = moveSettings.Path[number].Location;
            MapCoordinate locationForY = moveSettings.Path[number].Location;
            MapCoordinate locationForX = moveSettings.Path[number].Location;
            MapField mapField = moves.GetEngine().StrategicMap.MapContainer.GetField(locationForX.X, locationForY.Y, locationForLevel.MapLevel);
            sbyte fieldPlayerNumber = (sbyte)PlayerIdExtensions.ToOriginal(mapField.GetPlayer());
            isValid = fieldPlayerNumber == -1 || fieldPlayerNumber == playerNumber;
            number++;
        }
        int unitCount;
        int transporters;
        int capacity;
        if (isValid)
        {
            unitCount = 0;
            transporters = 0;
            capacity = 8;
            MoveSettings moveSettings2 = moves.GetMoveSettings(index);
            AddArmy((ArmyHexSprite)moves.GetMoveSettings(index).MoveObject!, selection: moveSettings2.Selection.TruncateToByte());
            MapCoordinate moveLocation = moves.GetMoveSettings(index).MoveLocation;
            MapField mapField = moves.GetEngine().StrategicMap.MapContainer.GetField(moveLocation.X, moveLocation.Y, moveLocation.MapLevel);
            ArmyHexSprite? armyHexSprite = mapField.GetArmyHexSprite();
            if (armyHexSprite is not null)
            {
                AddArmy(armyHexSprite, selection: 255);
            }
            for (number = moves.Count - 1; number >= 0; number--)
            {
                if (number != index)
                {
                    moveSettings = moves.GetMoveSettings(number);
                    bool isSameDestination = moveSettings.Valid && moves.GetMoveSettings(index).GetMovePrio() >= moveSettings.GetMovePrio();
                    if (isSameDestination)
                    {
                        MapCoordinate ownMoveLocation = moves.GetMoveSettings(index).MoveLocation;
                        isSameDestination = moveSettings.MoveLocation == ownMoveLocation;
                    }
                    if (isSameDestination)
                    {
                        AddArmy((ArmyHexSprite)moveSettings.MoveObject!, selection: moveSettings.Selection.TruncateToByte());
                    }
                }
            }
            isValid = unitCount <= capacity && transporters <= 1;
        }
        return isValid;
        [CompilerGenerated]
        void AddArmy(ArmyHexSprite armyHexSprite, int selection)
        {
            int selectedCount = armyHexSprite.Army.SelectionCount(selection);
            unitCount += selectedCount;
            Troop? troop = armyHexSprite.Army.Transporter(selection);
            if (troop is not null)
            {
                transporters++;
                if (troop.GetTransportCapacity() + 1 < capacity)
                {
                    capacity = troop.GetTransportCapacity() + 1;
                }
            }
        }
    }
}

public enum SelectedArmyMode : byte
{
    Default = 0, BuildRoads = 1
}
