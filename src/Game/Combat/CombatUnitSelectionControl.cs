// Translated from AoWTC.pas.
using Aow.Engine.Nodes;

using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;

using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;

using Aow.Game.World.Terrain;
using Aow.Rtl;

namespace Aow.Game.Combat;

// PathInvalid. TargetImages. RangedPathHexSprite. TargetX. TargetY. CursorImage. CursorFrame.
// RangedPath. Obstacles
public sealed class CombatUnitSelectionControl : MoveSelector
{
    // AoWTC.pas:2723
    public CombatUnitSelectionControl(EngineObject creator) : base(creator)
    {
        RangedPath = new Point3DList();
        Obstacles = [];
        RangedPathHexSprite = new RangedPathHexSprite(null) { Holder = Creator.CreationHolder() };
        RangedPathHexSprite.Activate();
        TargetImages = Creator.GetEngine().GamePack.ImageLibraryManager.LinkToImageLibrary(ImageLibraryManagerCategories.Disk, fileName: "TargHex.ILB");
    }

    private PathKinds _pathInvalid;

    // CreateMoveControlSettings builds these settings, and the path writer reads them from here.
    // The base constructor asks for the settings, and the override below sets it then.
    private CombatMoveControlSettings _combatMoveSettings = null!;

    public CustomImageLibrary? TargetImages { get; }
    public RangedPathHexSprite RangedPathHexSprite { get; }

    private int _targetX;
    private int _targetY;
    private int _cursorImage;
    private int _cursorFrame;

    public HexSprite? MouseOverTarget { get; private set; }

    public Point3DList RangedPath { get; private set; }
    public DelphiList<RangedObstacle> Obstacles { get; private set; }

    // AoWTC.pas:2733
    public override void Dispose()
    {
        for (int i = 0, last = Obstacles.Count - 1; i <= last; i++)
        {
            (Obstacles[i] as IDisposable)?.Dispose();
        }

        Obstacles.Dispose();
        RangedPath.Dispose();
        RangedPathHexSprite.Dispose();
        Creator.GetEngine().GamePack.ImageLibraryManager.ReleaseImageLibrary(ImageLibraryManagerCategories.Disk, fileName: "TargHex.ILB");
        base.Dispose();
    }

    // AoWTC.pas:3080
    public override void MouseDownEvent(object? sender, EventArgs e)
    {
        TacticalBattleUnitHexSprite? unitHexSprite;
        CombatMap combatMap = Creator.GetEngine().CombatMap;
        if (combatMap.SeatedCombatPlayer == combatMap.CurrentCombatPlayer)
        {
            if (!combatMap.Players.GetPlayers(combatMap.CurrentCombatPlayer).Auto)
            {
                if (combatMap.Mouse.Button == MouseButton.Right)
                {
                    if (TacticalBattleUnitHexSprite is not null && TacticalBattleUnitHexSprite.SelectedAbility > -1)
                    {
                        _ = TacticalBattleUnitHexSprite.SelectAbility(-1);
                        return;
                    }

                    Unselect();
                }
                else
                {
                    int index;
                    int deltaX;
                    int deltaY;
                    CombatMap engineCombatMap = Creator.GetEngine().CombatMap;
                    if (engineCombatMap.Mouse.Shift.Contains(ShiftStates.Shift))
                    {
                        if (MoveSettingsList.GetCount() == 1 && MoveSettingsList.GetMoveSettings(0).Path.Count != 0)
                        {
                            PathStep stepForLevel = MoveSettingsList.GetMoveSettings(0).Path[0];
                            PathStep stepForY = MoveSettingsList.GetMoveSettings(0).Path[0];
                            PathStep stepForX = MoveSettingsList.GetMoveSettings(0).Path[0];
                            if (!ValidMultiMoveSelection(engineCombatMap.MapContainer.GetField(stepForX.Location.X, stepForY.Location.Y, stepForLevel.Location.MapLevel)))
                            {
                                return;
                            }
                        }

                        CombatMap findOwnedChildCombatMap = Creator.GetEngine().CombatMap;
                        // Off-map HexY == -1 skips GetField (docs/specs/deviations.md section 80).
                        if (findOwnedChildCombatMap.Mouse.HexX != -1 && findOwnedChildCombatMap.Mouse.HexY != -1)
                        {
                            int hexY = findOwnedChildCombatMap.Mouse.HexY;
                            int hexX = findOwnedChildCombatMap.Mouse.HexX;
                            unitHexSprite = findOwnedChildCombatMap.MapContainer.GetField(hexX, hexY, findOwnedChildCombatMap.ViewMapLevel).FindOwnedChild<TacticalBattleUnitHexSprite>(TacticalBattleUnitHexSprite.ClassId);
                            if (unitHexSprite is not null && unitHexSprite.Unit.CombatPlayer == findOwnedChildCombatMap.SeatedCombatPlayer)
                            {
                                index = MoveSettingsList.IndexOfMoveObject(unitHexSprite);
                                if (index == -1)
                                {
                                    _ = AddUnit(unitHexSprite);
                                    Update();
                                    Creator.GetEngine().CombatMap.Selection.SelectLocationHexSprite(unitHexSprite);
                                    if (unitHexSprite.Unit.GetLocked())
                                    {
                                        int indexOfMoveObject = MoveSettingsList.IndexOfMoveObject(unitHexSprite);
                                        MoveSettingsList.GetMoveSettings(indexOfMoveObject).Path.Clear();
                                    }
                                    else
                                    {
                                        if (MoveSettingsList.GetMoveSettings(0).Path.Count > 0)
                                        {
                                            MoveSettings settingsForX = MoveSettingsList.GetMoveSettings(0);
                                            PathStep lastStepForX = MoveSettingsList.GetMoveSettings(0).Path[settingsForX.Path.Count - 1];
                                            deltaX = unitHexSprite.HexX - lastStepForX.Location.X;
                                            MoveSettings settingsForY = MoveSettingsList.GetMoveSettings(0);
                                            PathStep lastStepForY = MoveSettingsList.GetMoveSettings(0).Path[settingsForY.Path.Count - 1];
                                            deltaY = unitHexSprite.HexY - lastStepForY.Location.Y;
                                            PathStep firstStepForY = MoveSettingsList.GetMoveSettings(0).Path[0];
                                            PathStep firstStepForX = MoveSettingsList.GetMoveSettings(0).Path[0];
                                            CalculateMovePath(MoveSettingsList.IndexOfMoveObject(unitHexSprite), (firstStepForX.Location.X + deltaX).TruncateToSByte(), (firstStepForY.Location.Y + deltaY).TruncateToSByte(), mapLevel: 0);
                                        }
                                    }

                                    SetCurrentMove(-1);
                                    NormalizeSelection();
                                }
                                else
                                {
                                    unitHexSprite.Unselect();
                                    DeleteMoveObject(index);
                                    SetCurrentMove(MoveSettingsList.GetCount() - 1);
                                    Update();
                                    NormalizeSelection();
                                }
                            }
                        }
                    }
                    else
                    {
                        CombatMap containsCombatMap = Creator.GetEngine().CombatMap;
                        if (containsCombatMap.Mouse.Shift.Contains(ShiftStates.Ctrl))
                        {
                            // Off-map HexY == -1 skips GetField (docs/specs/deviations.md section 80).
                            if (MoveSettingsList.GetCount() > 0 && containsCombatMap.Mouse.HexX != -1 && containsCombatMap.Mouse.HexY != -1)
                            {
                                int hexY = containsCombatMap.Mouse.HexY;
                                int hexX = containsCombatMap.Mouse.HexX;
                                unitHexSprite = containsCombatMap.MapContainer.GetField(hexX, hexY, containsCombatMap.ViewMapLevel).FindOwnedChild<TacticalBattleUnitHexSprite>(TacticalBattleUnitHexSprite.ClassId);
                                if (unitHexSprite is not null && unitHexSprite.Unit.CombatPlayer == containsCombatMap.SeatedCombatPlayer)
                                {
                                    index = MoveSettingsList.IndexOfMoveObject(unitHexSprite);
                                    if (index == -1)
                                    {
                                        _ = AddUnit(unitHexSprite);
                                        Update();
                                        Creator.GetEngine().CombatMap.Selection.SelectLocationHexSprite(unitHexSprite);
                                        if (unitHexSprite.Unit.GetLocked())
                                        {
                                            int indexOfMoveObject = MoveSettingsList.IndexOfMoveObject(unitHexSprite);
                                            MoveSettingsList.GetMoveSettings(indexOfMoveObject).Path.Clear();
                                        }
                                        else
                                        {
                                            if (MoveSettingsList.GetMoveSettings(0).Path.Count > 0)
                                            {
                                                MoveSettings settingsForX = MoveSettingsList.GetMoveSettings(0);
                                                PathStep lastStepForX = MoveSettingsList.GetMoveSettings(0).Path[settingsForX.Path.Count - 1];
                                                deltaX = unitHexSprite.HexX - lastStepForX.Location.X;
                                                MoveSettings settingsForY = MoveSettingsList.GetMoveSettings(0);
                                                PathStep lastStepForY = MoveSettingsList.GetMoveSettings(0).Path[settingsForY.Path.Count - 1];
                                                deltaY = unitHexSprite.HexY - lastStepForY.Location.Y;
                                                PathStep firstStepForY = MoveSettingsList.GetMoveSettings(0).Path[0];
                                                PathStep firstStepForX = MoveSettingsList.GetMoveSettings(0).Path[0];
                                                CalculateMovePath(MoveSettingsList.IndexOfMoveObject(unitHexSprite), (firstStepForX.Location.X + deltaX).TruncateToSByte(), (firstStepForY.Location.Y + deltaY).TruncateToSByte(), mapLevel: 0);
                                            }
                                        }

                                        SetCurrentMove(MoveSettingsList.IndexOfMoveObject(unitHexSprite));
                                    }
                                    else
                                    {
                                        if (CurrentMove != index)
                                        {
                                            SetCurrentMove(index);
                                            Update();
                                        }
                                        else
                                        {
                                            SetCurrentMove(-1);
                                        }
                                    }

                                    NormalizeSelection();
                                }
                            }
                        }
                        else
                        {
                            CombatMap getFieldCombatMap = Creator.GetEngine().CombatMap;
                            if (getFieldCombatMap.Mouse.HexX != -1)
                            {
                                if (TacticalBattleUnitHexSprite is not null)
                                {
                                    // Off-map HexY == -1 skips GetField while CurrentMove == -1 still enters ExecuteMoveSelection (docs/specs/deviations.md section 80).
                                    if (getFieldCombatMap.Mouse.HexY != -1)
                                    {
                                        int hexY = getFieldCombatMap.Mouse.HexY;
                                        int hexX = getFieldCombatMap.Mouse.HexX;
                                        unitHexSprite = getFieldCombatMap.MapContainer.GetField(hexX, hexY, getFieldCombatMap.ViewMapLevel).FindOwnedChild<TacticalBattleUnitHexSprite>(TacticalBattleUnitHexSprite.ClassId);
                                        CombatTargetTypes targets;
                                        if (TacticalBattleUnitHexSprite.SelectedAbility == -1)
                                        {
                                            targets = CombatTargetTypes.Enemy;
                                        }
                                        else
                                        {
                                            if (TacticalBattleUnitHexSprite.SelectedAbility == 52)
                                            {
                                                TacticalBattleUnitHexSprite tacticalBattleUnitHexSprite = TacticalBattleUnitHexSprite;
                                                TacticalBattleUnitHexSprite tacticalBattleUnitHexSprite2 = TacticalBattleUnitHexSprite;
                                                SpellCombatInfo spellInfo = default;
                                                Creator.GetEngine().GamePack.SpellControl[SpellId.FromRawOrNull(tacticalBattleUnitHexSprite2.SelectedSpell)].GetCombatInfo(tacticalBattleUnitHexSprite.Unit.Troop, info: ref spellInfo);
                                                targets = spellInfo.TargetTypes;
                                            }
                                            else
                                            {
                                                TacticalBattleUnitHexSprite tacticalBattleUnitHexSprite = TacticalBattleUnitHexSprite;
                                                TacticalBattleUnitHexSprite tacticalBattleUnitHexSprite2 = TacticalBattleUnitHexSprite;
                                                AbilityCombatInfo abilityInfo = default;
                                                Creator.GetEngine().GamePack.AbilityControl[AbilityId.FromInt32(tacticalBattleUnitHexSprite2.SelectedAbility)].GetCombatInfo(tacticalBattleUnitHexSprite.Unit.Troop, info: ref abilityInfo);
                                                targets = abilityInfo.TargetTypes;
                                            }
                                        }

                                        if (unitHexSprite is null)
                                        {
                                            ExecuteMoveSelection();
                                        }
                                        else
                                        {
                                            sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(TacticalBattleUnitHexSprite.Unit.GetPlayer());
                                            if (PlayerIdExtensions.ToOriginal(unitHexSprite.Unit.GetPlayer()) == playerNumber && !targets.Contains(CombatTargetTypes.Friend))
                                            {
                                                Creator.GetEngine().CombatMap.Selection.UnselectLocation();
                                                Creator.GetEngine().CombatMap.Selection.SelectLocationHexSprite(unitHexSprite);
                                            }
                                            else
                                            {
                                                sbyte selectedPlayerNumber = (sbyte)PlayerIdExtensions.ToOriginal(TacticalBattleUnitHexSprite.Unit.GetPlayer());
                                                bool isValidTarget = PlayerIdExtensions.ToOriginal(unitHexSprite.Unit.GetPlayer()) == selectedPlayerNumber && targets.Contains(CombatTargetTypes.Friend);
                                                if (!isValidTarget)
                                                {
                                                    sbyte selectedPlayerNumberForEnemy = (sbyte)PlayerIdExtensions.ToOriginal(TacticalBattleUnitHexSprite.Unit.GetPlayer());
                                                    isValidTarget = PlayerIdExtensions.ToOriginal(unitHexSprite.Unit.GetPlayer()) != selectedPlayerNumberForEnemy && targets.Contains(CombatTargetTypes.Enemy);
                                                }

                                                if (isValidTarget)
                                                {
                                                    ExecuteMoveSelection();
                                                }
                                            }
                                        }
                                    }
                                }
                                else
                                {
                                    ExecuteMoveSelection();
                                }
                            }
                        }
                    }
                }
            }
        }
        else
        {
            CombatMap unselectLocationCombatMap = Creator.GetEngine().CombatMap;
            int hexY = unselectLocationCombatMap.Mouse.HexY;
            int hexX = unselectLocationCombatMap.Mouse.HexX;
            // Off-map coordinates skip GetField while still unselecting (docs/specs/deviations.md section 80).
            unitHexSprite = hexX != -1 && hexY != -1
                ? unselectLocationCombatMap.MapContainer.GetField(hexX, hexY, unselectLocationCombatMap.ViewMapLevel).FindOwnedChild<TacticalBattleUnitHexSprite>(TacticalBattleUnitHexSprite.ClassId)
                : null;
            unselectLocationCombatMap.Selection.UnselectLocation();
            if (unitHexSprite is not null && Creator.GetEngine().CombatMap.Mouse.Button == MouseButton.Left)
            {
                Creator.GetEngine().CombatMap.Selection.SelectLocationHexSprite(unitHexSprite);
            }
        }
    }

    // AoWTC.pas:2823
    public override void CalculateMovePath(int index, int x, int y, int mapLevel)
    {
        MoveSettings moveSettings = MoveSettingsList.GetMoveSettings(index);
        DelphiList<MovementHexSprite> movements = [];
        // The marks stand on the map while the path is found. A path that fails takes them away too, because a mark
        // that stays blocks its hex (deviations.md section 274).
        using HeldLock marks = new("path marks", release: () =>
        {
            for (int i = 0, last = movements.Count - 1; i <= last; i++)
            {
                (movements[i] as IDisposable)?.Dispose();
            }
        });
        if (MoveSettingsList.GetCount() > 0)
        {
            for (int i = 0, last = MoveSettingsList.GetCount() - 1; i <= last; i++)
            {
                if (i != index)
                {
                    if (MoveSettingsList.GetMoveSettings(i).Path.Count > 1)
                    {
                        MovementHexSprite movement = new(null) { Holder = Creator.CreationHolder() };
                        MoveSettings settingsForY = MoveSettingsList.GetMoveSettings(i);
                        PathStep lastStepForY = MoveSettingsList.GetMoveSettings(i).Path[settingsForY.Path.Count - 1];
                        MoveSettings settingsForX = MoveSettingsList.GetMoveSettings(i);
                        PathStep lastStepForX = MoveSettingsList.GetMoveSettings(i).Path[settingsForX.Path.Count - 1];
                        _ = Creator.GetEngine().CombatMap.PlaceHex(movement, lastStepForX.Location.X, lastStepForY.Location.Y, L: 0);
                        movement.Enabled = true;
                        _ = movements.Add(movement);
                        movement = new MovementHexSprite(null) { Holder = Creator.CreationHolder() };
                        PathStep firstStepForY = MoveSettingsList.GetMoveSettings(i).Path[0];
                        PathStep firstStepForX = MoveSettingsList.GetMoveSettings(i).Path[0];
                        _ = Creator.GetEngine().CombatMap.PlaceHex(movement, firstStepForX.Location.X, firstStepForY.Location.Y, L: 0);
                        movement.Enabled = false;
                        _ = movements.Add(movement);
                    }
                }
            }
        }

        moveSettings.PathMovePoints = 0;
        // AddUnit gave the settings their unit.
        TacticalBattleUnitHexSprite unitHexSprite = (TacticalBattleUnitHexSprite)moveSettings.MoveObject!;
        // AoWTC.pas after 6dfdc3e ORs mmWallCrushing, the byte 01 at 0x41dc3c, for abilities 117 and 65.
        // CityWall.CanMoveOn then accepts the clicked wall hex.
        _combatMoveSettings.MoveFlags = TacticalBattleUnitHexSprite is not null && (TacticalBattleUnitHexSprite.SelectedAbility == 117 || TacticalBattleUnitHexSprite.SelectedAbility == 65)
            ? (CombatMoveModes)(byte)_pathInvalid | CombatMoveModes.WallCrushing
            : (CombatMoveModes)(byte)_pathInvalid;

        MoveControlSettings.Reset();
        int hexLevel = unitHexSprite.HexLevel;
        int hexY = unitHexSprite.HexY;
        int hexX = unitHexSprite.HexX;
        MoveControlSettings.SetSourcePosition(hexX, hexY, hexLevel);
        sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(unitHexSprite.Unit.GetPlayer());
        MoveControlSettings.Player = PlayerId.FromOriginal(playerNumber);
        MoveControlSettings.ArmyHexSprite = unitHexSprite;
        MoveControlSettings.Selection = 0;
        MoveControlSettings.SetDestinationPosition(x, y, mapLevel);
        _ = MoveControlSettings.MovePointTable;
        unitHexSprite.Unit.Troop.CreateMovePointTable(out MovePointTable movePointTable);
        MoveControlSettings.MovePointTable = movePointTable;
        Creator.GetEngine().CombatMap.MoveControl.ProcessMove(MoveControlSettings);
        MoveSettingsList.GetMoveSettings(index).Path.Assign(MoveControlSettings.Path);
        MoveSettingsList.GetMoveSettings(index).MovePoints = unitHexSprite.Unit.MovePoints;
        int moves = unitHexSprite.Unit.Moves;
        MoveSettingsList.GetMoveSettings(index).Moves = moves;
        if (MoveControlSettings.Path.Count != 0)
        {
            for (int i = 0, last = MoveControlSettings.Path.Count - 2; i <= last; i++)
            {
                PathStep stepForY = MoveControlSettings.Path[i];
                PathStep stepForX = MoveControlSettings.Path[i];
                CombatMap combatMap = Creator.GetEngine().CombatMap;
                bool isWall = combatMap.MapContainer.MapLevels[0].Field[stepForX.Location.X, stepForY.Location.Y].FindOwnedChild(CityWall.ClassId) is not null;
                if (!isWall)
                {
                    PathStep otherWallStepForY = MoveControlSettings.Path[i];
                    PathStep otherWallStepForX = MoveControlSettings.Path[i];
                    isWall = combatMap.MapContainer.MapLevels[0].Field[otherWallStepForX.Location.X, otherWallStepForY.Location.Y].FindOwnedChild(2_229_510) is not null;
                }

                if (isWall)
                {
                    PathStep wallStepForY = MoveControlSettings.Path[i];
                    PathStep wallStepForX = MoveControlSettings.Path[i];
                    MapField mapField = combatMap.MapContainer.MapLevels[0].Field[wallStepForX.Location.X, wallStepForY.Location.Y];
                    moveSettings.Path.List[i] = moveSettings.Path.List[i] with { MoveCost = MoveControlSettings.MovePointTable.CostOf(mapField.TerrainNumber, overlayIndex: -1 - MovementTables.FirstOverlay) };
                }
                else
                {
                    PathStep overlayStepForY = MoveControlSettings.Path[i];
                    PathStep overlayStepForX = MoveControlSettings.Path[i];
                    MapField overlayField = combatMap.MapContainer.MapLevels[0].Field[overlayStepForX.Location.X, overlayStepForY.Location.Y];
                    PathStep terrainStepForY = MoveControlSettings.Path[i];
                    PathStep terrainStepForX = MoveControlSettings.Path[i];
                    MapField terrainField = combatMap.MapContainer.MapLevels[0].Field[terrainStepForX.Location.X, terrainStepForY.Location.Y];
                    moveSettings.Path.List[i] = moveSettings.Path.List[i] with { MoveCost = MoveControlSettings.MovePointTable.CostOf(terrainField.TerrainNumber, overlayIndex: overlayField.OverlayType.ToOriginal() - MovementTables.FirstOverlay) };
                }
            }

            moveSettings.PathMovePoints = moveSettings.Path.PositionToMovePoints(0);
            MoveControlSettings.Path.Clear();
        }
    }

    // AoWTC.pas:3178
    public override void UpdateMoveCursor()
    {
        MapField field;
        int cost;
        TacticalBattleUnitHexSprite? unitHexSprite;
        TacticalBattleUnitHexSprite? targetHexSprite;
        CombatTargetTypes targets;
        CityWall? wall;
        SpellCombatInfo spellInfo = default;
        AbilityCombatInfo abilityInfo = default;
        CombatMap? combatMap = Creator.FindEngine()?.CombatMapOrNull;
        if (combatMap is null)
        {
            return;
        }

        unitHexSprite = TacticalBattleUnitHexSprite;
        combatMap.Mouse.CursorMode = 0;
        if (combatMap.Mouse.HexX == -1)
        {
            return;
        }

        if (combatMap.Mouse.HexY == -1)
        {
            return;
        }

        if (unitHexSprite is null)
        {
            return;
        }

        int hexY = combatMap.Mouse.HexY;
        int hexX = combatMap.Mouse.HexX;
        field = combatMap.MapContainer.GetField(hexX, hexY, combatMap.ViewMapLevel);
        if (combatMap.ExplorationEnabled && !field.GetExplored(combatMap.SeatedPlayer))
        {
            goto FinishCursor;
        }

        targetHexSprite = field.FindOwnedChild<TacticalBattleUnitHexSprite>(TacticalBattleUnitHexSprite.ClassId);
        CombatMap engineCombatMap = Creator.GetEngine().CombatMap;
        if (unitHexSprite.Unit.CombatPlayer != engineCombatMap.SeatedCombatPlayer && targetHexSprite is not null)
        {
            engineCombatMap.Mouse.CursorMode = 257;
            goto FinishCursor;
        }

        if (unitHexSprite.SelectedAbility > -1)
        {
            _cursorFrame++;
            if (_cursorFrame >= 5)
            {
                _cursorFrame = 0;
                int heldImage = _cursorImage;
                _cursorImage = TacticalArithmetic.WrappedUInt16Add(heldImage, amount: 1);
                TacticalArithmetic.AddUInt16(heldImage, amount: 1, procedure: "TCombatUnitSelectionControl.UpdateMoveCursor");
            }

            if (unitHexSprite.SelectedAbility == 52)
            {
                Creator.GetEngine().GamePack.SpellControl[SpellId.FromRawOrNull(unitHexSprite.SelectedSpell)].GetCombatInfo(unitHexSprite.Unit.Troop, info: ref spellInfo);
                targets = spellInfo.TargetTypes;
            }
            else
            {
                Creator.GetEngine().GamePack.AbilityControl[AbilityId.FromInt32(unitHexSprite.SelectedAbility)].GetCombatInfo(unitHexSprite.Unit.Troop, info: ref abilityInfo);
                targets = abilityInfo.TargetTypes;
            }

            if (targetHexSprite is null || (targetHexSprite == unitHexSprite && !targets.Contains(CombatTargetTypes.Friend)))
            {
                if (_cursorImage is < 85 or > 88)
                {
                    _cursorImage = 85;
                }
            }
            else
            {
                GamePack gamePack = Creator.GetEngine().GamePack;
                if (gamePack.AbilityControl[AbilityId.FromInt32(unitHexSprite.SelectedAbility)].GetCombatMode(unitHexSprite.Unit.Troop) == CombatMode.Touch)
                {
                    if (((targets.Contains(CombatTargetTypes.Friend) && unitHexSprite.Unit.Side == targetHexSprite.Unit.Side) || (targets.Contains(CombatTargetTypes.Enemy) && unitHexSprite.Unit.Side != targetHexSprite.Unit.Side)) && gamePack.AbilityControl.GetAbility<TouchAbility>(AbilityId.FromInt32(unitHexSprite.SelectedAbility)).CanTouch(unitHexSprite.Unit, target: targetHexSprite.Unit))
                    {
                        if (_cursorImage is < 105 or > 107)
                        {
                            _cursorImage = 105;
                        }
                    }
                    else
                    {
                        _cursorImage = 89;
                    }
                }
                else
                {
                    if ((targets.Contains(CombatTargetTypes.Friend) && unitHexSprite.Unit.Side == targetHexSprite.Unit.Side) || (targets.Contains(CombatTargetTypes.Enemy) && unitHexSprite.Unit.Side != targetHexSprite.Unit.Side))
                    {
                        if (_cursorImage is < 80 or > 83)
                        {
                            _cursorImage = 80;
                        }
                    }
                    else
                    {
                        _cursorImage = 89;
                    }
                }
            }

            CombatMap mouseCombatMap = Creator.GetEngine().CombatMap;
            mouseCombatMap.Mouse.CursorMode = 256;
            mouseCombatMap.Mouse.Cursor = _cursorImage;
        }
        else
        {
            if (targetHexSprite is not null && targetHexSprite != unitHexSprite)
            {
                if (targetHexSprite.Unit.GetPlayer() == unitHexSprite.Unit.GetPlayer())
                {
                    Creator.GetEngine().CombatMap.Mouse.CursorMode = 257;
                }
                else
                {
                    if (unitHexSprite.Unit.GetAbilityEnabled(AbilityId.Flying) || !targetHexSprite.Unit.GetAbilityEnabled(AbilityId.Flying))
                    {
                        Creator.GetEngine().CombatMap.Mouse.CursorMode = 258;
                    }
                    else
                    {
                        _cursorImage = 89;
                        CombatMap creatorCombatMap = Creator.GetEngine().CombatMap;
                        creatorCombatMap.Mouse.CursorMode = 256;
                        creatorCombatMap.Mouse.Cursor = _cursorImage;
                    }
                }
            }
        }

    FinishCursor:
        if (Creator.GetEngine().CombatMap.Mouse.CursorMode != 0)
        {
            return;
        }

        CombatMap getExploredCombatMap = Creator.GetEngine().CombatMap;
        if (unitHexSprite.Unit.GetPlayer() == getExploredCombatMap.SeatedPlayer)
        {
            if (GetMoveTypes().Contains(MoveTypes.Walking))
            {
                getExploredCombatMap.Mouse.Cursor = 64;
            }
            else
            {
                if (GetMoveTypes().Contains(MoveTypes.Swimming))
                {
                    getExploredCombatMap.Mouse.Cursor = 66;
                }
                else
                {
                    if (GetMoveTypes().Contains(MoveTypes.Flying))
                    {
                        getExploredCombatMap.Mouse.Cursor = 68;
                    }
                }
            }

            cost = MoveControlSettings.MovePointTable.CostOf(field.TerrainNumber, overlayIndex: field.OverlayType.ToOriginal() - MovementTables.FirstOverlay);
            if (unitHexSprite.Unit.MovePoints == 0)
            {
                cost = 0;
            }
            else
            {
                wall = field.FindOwnedChild<CityWall>(CityWall.ClassId) ?? field.FindOwnedChild(2_229_510) as CityWall;
                if (wall is not null)
                {
                    if (wall is not CityWallDoor || unitHexSprite.Unit.Side == CombatSideIndex.Attacker)
                    {
                        cost = -1;
                    }

                    if (wall is not CityWallDoor && unitHexSprite.Unit.Troop.GetAbilityEnabled(AbilityId.WallClimbing))
                    {
                        cost = 1;
                    }

                    if (unitHexSprite.Unit.Troop.GetAbilityEnabled(AbilityId.PassWall) || unitHexSprite.Unit.Troop.GetAbilityEnabled(AbilityId.Flying))
                    {
                        cost = 1;
                    }
                }
            }

            if (cost <= 0 || (getExploredCombatMap.ExplorationEnabled && !field.GetExplored(getExploredCombatMap.SeatedPlayer)))
            {
                getExploredCombatMap.Mouse.Cursor = getExploredCombatMap.Mouse.Cursor + 1;
            }

            getExploredCombatMap.Mouse.CursorMode = 256;
        }
    }

    // AoWTC.pas:2744
    public override MoveControlSettings CreateMoveControlSettings()
    {
        _combatMoveSettings = RefCountedInitialization.Run(
            () => new CombatMoveControlSettings(null),
            initialize: built => built.Holder = Creator.CreationHolder());
        return _combatMoveSettings;
    }

    // AoWTC.pas:2754
    public override void SetCurrentMove(int moveIndex)
    {
        if (CurrentMove != -1 && TacticalBattleUnitHexSprite is not null)
        {
            TacticalBattleUnitHexSprite tacticalBattleUnitHexSprite = TacticalBattleUnitHexSprite;
            Creator.GetEngine().CombatMap.Selection.TriggerDeselectEvent(tacticalBattleUnitHexSprite);
        }

        base.SetCurrentMove(moveIndex);
        if (CurrentMove != -1 && TacticalBattleUnitHexSprite is not null)
        {
            TacticalBattleUnitHexSprite tacticalBattleUnitHexSprite = TacticalBattleUnitHexSprite;
            Creator.GetEngine().CombatMap.Selection.TriggerSelectEvent(tacticalBattleUnitHexSprite);
        }
    }

    // AoWTC.pas:3316
    public override void Unselect()
    {
        DeactivateRangedPath();
        TacticalBattleUnitHexSprite?.SelectedAbility = -1;

        Creator.GetEngine().CombatMap.Selection.UnselectLocation();
        DeactivateMoveSelection();
        base.Unselect();
    }

    // AoWTC.pas:3274
    public override void ShowMovePaths(in LockedSurface surface)
    {
        base.ShowMovePaths(surface);
        if (TacticalBattleUnitHexSprite is not null)
        {
            if (TacticalBattleUnitHexSprite.SelectedAbility is not 65 and not 114)
            {
                return;
            }

            if (MoveSettingsList.GetCount() == 1 && MoveSettingsList.GetMoveSettings(0).Path.Count > 1)
            {
                int x = default;
                int y = default;
                for (int i = 1; i <= 6; i++)
                {
                    PathStep path = MoveSettingsList.GetMoveSettings(0).Path[1];
                    HexGeometry.CenterHexNumberToHex(MoveSettingsList.GetMoveSettings(0).Path[1].Location.X, path.Location.Y, hexNumber: i, ref x, ref y);
                    HexGeometry.HexToPixel(x, y, out int pixelX, out int pixelY);
                    CombatMap combatMap = Creator.GetEngine().CombatMap;
                    ImageDraw.Required(TargetImages, index: 0).Show(pixelX - combatMap.ViewPixelX - 8, pixelY - combatMap.ViewPixelY + 2, lockedSurface: surface);
                }
            }
        }
    }

    // AoWTC.pas:2747
    // Only this method adds to MoveSettingsList here, so each MoveObject of the list is a unit sprite and never null.
    public int AddUnit(TacticalBattleUnitHexSprite unitHexSprite)
    {
        int result = AddMoveObject(unitHexSprite);
        MoveSettingsList.GetMoveSettings(result).MovePoints = unitHexSprite.Unit.MovePoints;
        int moves = unitHexSprite.Unit.Moves;
        MoveSettingsList.GetMoveSettings(result).Moves = moves;
        return result;
    }

    // AoWTC.pas:2763
    public TacticalBattleUnitHexSprite? TacticalBattleUnitHexSprite => CurrentMove != -1
        ? MoveSettingsList.GetMoveSettings(CurrentMove).MoveObject as TacticalBattleUnitHexSprite
        : null;

    // AoWTC.pas:2770
    public MoveTypes GetMoveTypes()
    {
        return CurrentMove != -1
            ? ((TacticalBattleUnitHexSprite)MoveSettingsList.GetMoveSettings(CurrentMove).MoveObject!).Unit.Troop.GetMoveTypes()
            : MoveTypes.None;
    }

    // AoWTC.pas:2777
    public void RectangleSelectEvent(object? sender, EventArgs e)
    {
        DelphiList<TacticalBattleUnitHexSprite> unitHexSprites = [];
        Rect selectionRectangle = ((GameMapMouse)sender!).SelectionRectangle;
        CombatMap combatMap = Creator.GetEngine().CombatMap;
        MapLevel level = combatMap.MapContainer.MapLevels[combatMap.ViewMapLevel];
        HexGeometry.PixelToHex(selectionRectangle.Left, vertical: selectionRectangle.Top, out int leftHexX, out int topHexY);
        HexGeometry.PixelToHex(selectionRectangle.Right, vertical: selectionRectangle.Bottom, out int rightHexX, out int bottomHexY);
        for (int x = leftHexX - 1, last = rightHexX + 1; x <= last; x++)
        {
            for (int y = topHexY - 1, lastY = bottomHexY + 1; y <= lastY; y++)
            {
                HexGeometry.HexToPixel(x, y, out int pixelX, out int pixelY);
                pixelX += 16;
                pixelY += 8;
                if (x >= 0 && x < level.Width && y > 0 && y < level.Height && pixelX >= selectionRectangle.Left && pixelX < selectionRectangle.Right && pixelY >= selectionRectangle.Top && pixelY < selectionRectangle.Bottom)
                {
                    MapField field = level.Field[x, y];
                    TacticalBattleUnitHexSprite? unitHexSprite = field.FindOwnedChild<TacticalBattleUnitHexSprite>(TacticalBattleUnitHexSprite.ClassId);
                    if (unitHexSprite is not null && unitHexSprite.Unit.CombatPlayer == combatMap.SeatedCombatPlayer)
                    {
                        _ = unitHexSprites.Add(unitHexSprite);
                    }
                }
            }
        }

        if (unitHexSprites.Count != 0)
        {
            Clear();
            Creator.GetEngine().CombatMap.Selection.UnselectLocation();
            for (int i = 0, last = unitHexSprites.Count - 1; i <= last; i++)
            {
                // The loop above added only sprites that it found.
                _ = AddUnit(unitHexSprites[i]!);
                TacticalBattleUnitHexSprite selectedSprite = unitHexSprites[i]!;
                Creator.GetEngine().CombatMap.Selection.SelectLocationHexSprite(selectedSprite);
            }

            if (unitHexSprites.Count == 1)
            {
                SetCurrentMove(0);
            }
            else
            {
                SetCurrentMove(-1);
            }

            Update();
        }
    }

    // AoWTC.pas:2807
    public void MoveSelectionEvent()
    {
        CombatMap combatMap = Creator.GetEngine().CombatMap;
        if (combatMap.SeatedCombatPlayer == combatMap.CurrentCombatPlayer)
        {
            if (combatMap.Mouse.Capture != this)
            {
                combatMap.Selection.UnselectLocation();
            }
            else
            {
                CombatMap engineCombatMap = Creator.GetEngine().CombatMap;
                if (engineCombatMap.Mouse.Button == MouseButton.Right)
                {
                    if (RangedPath.Count == 0)
                    {
                        engineCombatMap.Selection.UnselectLocation();
                    }
                    else
                    {
                        RangedPath.Clear();
                        MouseOverTarget = null;
                        Creator.GetEngine().CombatMap.OnMouseOverTargetChanged(MouseOverTarget);
                    }
                }
                else
                {
                    CombatMap mouseCombatMap = Creator.GetEngine().CombatMap;
                    if (mouseCombatMap.Mouse.Capture == this && mouseCombatMap.Mouse.Button == MouseButton.Left)
                    {
                        ExecuteMoveSelection();
                    }
                }
            }
        }
    }

    // AoWTC.pas:2887
    public void CalculateRangedPath(int x, int y)
    {
        RangedPath.Clear();
        int direction = 0;
        int last = Obstacles.Count - 1;
        for (; direction <= last; direction += 1)
        {
            (Obstacles[direction] as IDisposable)?.Dispose();
        }

        Obstacles.Clear();
        TacticalBattleUnitHexSprite? unitHexSprite = TacticalBattleUnitHexSprite;
        if (unitHexSprite is null)
        {
            return;
        }

        if (Creator.GetEngine().CombatMap.MapContainer.MapLevels[0].Field[x, y].TerrainNumber != TerrainType.Border.ToOriginal())
        {
            int range;
            if (unitHexSprite.SelectedAbility == 52)
            {
                SpellCombatInfo info = default;
                Creator.GetEngine().GamePack.SpellControl[SpellId.FromRawOrNull(unitHexSprite.SelectedSpell)].GetCombatInfo(unitHexSprite.Unit.Troop, ref info);
                range = info.Range > 0 ? info.Range.TruncateToUInt16() : 100;
            }
            else
            {
                // The test at the start of the method found the current unit, and it stays the current one.
                TacticalBattleUnitHexSprite tacticalBattleUnitHexSprite = TacticalBattleUnitHexSprite!;
                GamePack gamePack = Creator.GetEngine().GamePack;
                if (gamePack.AbilityControl[AbilityId.FromInt32(unitHexSprite.SelectedAbility)].GetCombatMode(tacticalBattleUnitHexSprite.Unit.Troop) == CombatMode.LongRange)
                {
                    range = 12;
                }
                else
                {
                    TacticalBattleUnitHexSprite tacticalBattleUnitHexSprite2 = TacticalBattleUnitHexSprite!;
                    range = gamePack.AbilityControl[AbilityId.FromInt32(unitHexSprite.SelectedAbility)].GetCombatMode(tacticalBattleUnitHexSprite2.Unit.Troop) == CombatMode.MediumRange
                        ? 8
                        : 4;
                }
            }

            bool isInRange = unitHexSprite.Unit.Moves == unitHexSprite.Unit.MovePoints && x > 0;
            if (isInRange)
            {
                int unitHexY = unitHexSprite.HexY;
                isInRange = HexGeometry.DeltaHexToRadius(x, y, unitHexSprite.HexX, unitHexY) <= range;
            }

            if (isInRange)
            {
                // { Original retains this unused with temporary. }
                _ = TacticalBattleUnitHexSprite;
                _targetX = x;
                _targetY = y;
                int unitHexY = unitHexSprite.HexY;
                direction = HexGeometry.DeltaHexToHexNumber(unitHexSprite.HexX, unitHexY, x, y);
                int hexX = x;
                int hexY = y;
                // The test at the start of the method found the current unit, and it stays the current one.
                switch (TacticalBattleUnitHexSprite!.SelectedAbility)
                {
                    case 30:
                    case >= 86 and <= 90:
                        int unitHexSpriteHexY = unitHexSprite.HexY;
                        if (TacticalTables.BreathAim(direction) is int aim)
                        {
                            HexGeometry.CenterHexNumberToHex(unitHexSprite.HexX, unitHexSpriteHexY, hexNumber: TacticalTables.BreathHexNumber[(aim * 12) - 12], ref hexX, ref hexY);
                        }

                        break;
                    case 52:
                        if (TacticalTables.SpellTypes[unitHexSprite.SelectedSpell] == BattleEffectType.Breath && TacticalTables.BreathAim(direction) is int spellAim)
                        {
                            int hexY2 = unitHexSprite.HexY;
                            HexGeometry.CenterHexNumberToHex(unitHexSprite.HexX, hexY2, hexNumber: TacticalTables.BreathHexNumber[(spellAim * 12) - 12], ref hexX, ref hexY);
                        }

                        break;
                    default:
                        break;
                }

                int sourceHexX = TacticalBattleUnitHexSprite.HexX;
                int sourceHexY = TacticalBattleUnitHexSprite.HexY;
                CombatSideIndex side = TacticalBattleUnitHexSprite.Unit.Side;
                TacticalBattleUnitHexSprite tacticalBattleUnitHexSprite = TacticalBattleUnitHexSprite;
                Point3DList rangedPath = RangedPath;
                DelphiList<RangedObstacle> obstacles = Obstacles;
                TacticalTables.MakeAbilityPath(side, ability: AbilityId.FromOriginal((short)TacticalBattleUnitHexSprite.SelectedAbility), spell: SpellId.FromRawOrNull(tacticalBattleUnitHexSprite.SelectedSpell), sourceHexX, sourceHexY, hexX.TruncateToInt16(), hexY.TruncateToInt16(), path: rangedPath, obstacles, engine: Creator.GetEngine()!);
                RangedPath = rangedPath;
                Obstacles = obstacles;
            }
        }

        RangedPathHexSprite.Selection = this;
        _ = Creator.GetEngine().CombatMap.DynamicFixedVisibleHexSprite.AddChild(RangedPathHexSprite);
    }

    // AoWTC.pas:2918
    public void MoveSelectedRoute()
    {
        if (MoveSettingsList.GetCount() > 0)
        {
            if (TacticalBattleUnitHexSprite is not null)
            {
                if (MoveSettingsList.GetMoveSettings(0).Path.Count > 0)
                {
                    MoveSettings moveSettings = MoveSettingsList.GetMoveSettings(0);
                    TacticalBattleUnitHexSprite unitHexSprite = TacticalBattleUnitHexSprite;
                    EngineObject? target;
                    if (unitHexSprite.SelectedAbility != 117)
                    {
                        PathStep stepForY = moveSettings.Path[0];
                        PathStep stepForX = moveSettings.Path[0];
                        target = Creator.GetEngine().CombatMap.MapContainer.MapLevels[0].Field[stepForX.Location.X, stepForY.Location.Y].FindOwnedChild(TacticalBattleUnitHexSprite.ClassId);
                    }
                    else
                    {
                        PathStep stepForY = moveSettings.Path[0];
                        PathStep stepForX = moveSettings.Path[0];
                        CombatMap combatMap = Creator.GetEngine().CombatMap;
                        target = combatMap.MapContainer.MapLevels[0].Field[stepForX.Location.X, stepForY.Location.Y].FindOwnedChild(CityWall.ClassId);
                        if (target is null)
                        {
                            PathStep wallStepForY = moveSettings.Path[0];
                            PathStep wallStepForX = moveSettings.Path[0];
                            target = combatMap.MapContainer.MapLevels[0].Field[wallStepForX.Location.X, wallStepForY.Location.Y].FindOwnedChild(2_229_510);
                        }
                    }

                    if (MoveSettingsList.GetMoveSettings(0).Path.MovePointsToPosition(unitHexSprite.Unit.MovePoints) == 0 && (target is not null || unitHexSprite.SelectedAbility is 65 or 114))
                    {
                        int movePoints = TacticalBattleUnitHexSprite.Unit.MovePoints;
                        if (movePoints > 0)
                        {
                            if (unitHexSprite.SelectedAbility == -1)
                            {
                                if (TacticalBattleUnitHexSprite.MeleeMoveTacticalBattle(moveSettings.Path))
                                {
                                    moveSettings.Path.Clear();
                                }
                            }
                            else
                            {
                                if (Creator.GetEngine().GamePack.AbilityControl[AbilityId.FromInt32(unitHexSprite.SelectedAbility)].GetCombatMode(unitHexSprite.Unit.Troop) == CombatMode.Touch)
                                {
                                    if (TacticalBattleUnitHexSprite.AbilityTouchMoveTacticalBattle(moveSettings.Path))
                                    {
                                        moveSettings.Path.Clear();
                                        UpdateMoveCursor();
                                    }
                                }
                            }
                        }
                    }
                    else
                    {
                        if (TacticalBattleUnit.MoveCombatUnit(unitHexSprite.Unit, moveSettings.Path))
                        {
                            moveSettings.Path.Clear();
                        }
                    }
                }
            }
        }
    }

    // AoWTC.pas:2943
    public void MoveUnits()
    {
        if (MoveSettingsList.GetCount() > 0)
        {
            if (MoveSettingsList.GetCount() > 1)
            {
                if (SetupMultiTacticalBattleUnitMove(MoveSettingsList))
                {
                    for (int i = 0, last = MoveSettingsList.GetCount() - 1; i <= last; i++)
                    {
                        MoveSettings moveSettings = MoveSettingsList.GetMoveSettings(i);
                        moveSettings.Path.Clear();
                    }
                }

                Creator.GetEngine().CombatMap.Selection.UnselectLocation();
                DeactivateMoveSelection();
                Clear();
            }
            else
            {
                MoveSelectedRoute();
            }
        }
    }

    // AoWTC.pas:2956
    public void ExecuteMoveSelection()
    {
        bool AllPathsValid()
        {
            bool isSameX = MoveSettingsList.GetMoveSettings(0).Path.Count > 0;
            if (isSameX)
            {
                PathStep path = MoveSettingsList.GetMoveSettings(0).Path[0];
                int hexX = Creator.GetEngine().CombatMap.Mouse.HexX;
                isSameX = path.Location.X == hexX;
            }

            bool isSameHex = isSameX;
            if (isSameHex)
            {
                PathStep path = MoveSettingsList.GetMoveSettings(0).Path[0];
                int hexY = Creator.GetEngine().CombatMap.Mouse.HexY;
                isSameHex = path.Location.Y == hexY;
            }

            bool result = isSameHex;
            int settingsIndex = MoveSettingsList.GetCount();
            while (result && settingsIndex != 0)
            {
                settingsIndex -= 1;
                MoveSettings moveSettings = MoveSettingsList.GetMoveSettings(settingsIndex);
                result = moveSettings.Path.Count != 0;
            }

            return result;
        }

        DeactivateRangedPath();
        if (MoveSettingsList.GetCount() > 1)
        {
            if (CurrentMove == -1)
            {
                if (!AllPathsValid())
                {
                    CombatMap combatMap = Creator.GetEngine().CombatMap;
                    bool isExplored = !combatMap.ExplorationEnabled;
                    if (!isExplored)
                    {
                        int hexY = combatMap.Mouse.HexY;
                        int hexX = combatMap.Mouse.HexX;
                        // Off-map coordinates skip GetField (docs/specs/deviations.md section 80).
                        isExplored = hexX != -1 && hexY != -1 && combatMap.MapContainer.GetField(hexX, hexY, combatMap.ViewMapLevel).GetExplored(combatMap.SeatedPlayer);
                    }

                    if (isExplored)
                    {
                        for (int i = 0, last = MoveSettingsList.GetCount() - 1; i <= last; i++)
                        {
                            MoveSettingsList.GetMoveSettings(i).Path.Clear();
                        }

                        for (int index = 0, last = MoveSettingsList.GetCount() - 1; index <= last; index++)
                        {
                            for (int otherIndex = index + 1, lastOtherIndex = MoveSettingsList.GetCount() - 1; otherIndex <= lastOtherIndex; otherIndex++)
                            {
                                int hexY = ((HexSprite)MoveSettingsList.GetMoveSettings(otherIndex).MoveObject!).HexY;
                                int hexX = ((HexSprite)MoveSettingsList.GetMoveSettings(otherIndex).MoveObject!).HexX;
                                int mouseHexY = combatMap.Mouse.HexY;
                                int otherDistance = HexGeometry.DeltaHexToRadius(combatMap.Mouse.HexX, mouseHexY, hexX, hexY);
                                int ownHexY = ((HexSprite)MoveSettingsList.GetMoveSettings(index).MoveObject!).HexY;
                                int ownHexX = ((HexSprite)MoveSettingsList.GetMoveSettings(index).MoveObject!).HexX;
                                int hexY3 = combatMap.Mouse.HexY;
                                if (otherDistance < HexGeometry.DeltaHexToRadius(combatMap.Mouse.HexX, hexY3, ownHexX, ownHexY))
                                {
                                    MoveSettingsList.ExchangeChildren(index, second: otherIndex);
                                }
                            }
                        }

                        // Off-map HexY == -1 clears the path instead of calling CalculateMovePath (docs/specs/deviations.md section 80).
                        if (((TacticalBattleUnitHexSprite)MoveSettingsList.GetMoveSettings(0).MoveObject!).Unit.GetLocked() || combatMap.Mouse.HexY == -1)
                        {
                            MoveSettingsList.GetMoveSettings(0).Path.Clear();
                        }
                        else
                        {
                            int hexY = combatMap.Mouse.HexY;
                            CalculateMovePath(0, combatMap.Mouse.HexX.TruncateToSByte(), hexY.TruncateToSByte(), mapLevel: combatMap.ViewMapLevel.TruncateToSByte());
                        }

                        if (MoveSettingsList.GetMoveSettings(0).Path.Count > 1)
                        {
                            int x = default;
                            int y = default;
                            for (int i = 1, last = MoveSettingsList.GetCount() - 1; i <= last; i++)
                            {
                                if (((TacticalBattleUnitHexSprite)MoveSettingsList.GetMoveSettings(i).MoveObject!).Unit.GetLocked())
                                {
                                    MoveSettingsList.GetMoveSettings(i).Path.Clear();
                                }
                                else
                                {
                                    int hexY = ((HexSprite)MoveSettingsList.GetMoveSettings(i).MoveObject!).HexY;
                                    int hexX = ((HexSprite)MoveSettingsList.GetMoveSettings(i).MoveObject!).HexX;
                                    int leaderHexY = ((HexSprite)MoveSettingsList.GetMoveSettings(0).MoveObject!).HexY;
                                    int direction = HexGeometry.DeltaHexToHexNumber(((HexSprite)MoveSettingsList.GetMoveSettings(0).MoveObject!).HexX, leaderHexY, hexX, hexY);
                                    PathStep path = MoveSettingsList.GetMoveSettings(0).Path[0];
                                    HexGeometry.CenterHexNumberToHex(MoveSettingsList.GetMoveSettings(0).Path[0].Location.X, path.Location.Y, hexNumber: direction, ref x, ref y);
                                    CalculateMovePath(i, x.TruncateToSByte(), y.TruncateToSByte(), mapLevel: 0);
                                }
                            }
                        }
                    }
                    else
                    {
                        for (int i = 0, last = MoveSettingsList.GetCount() - 1; i <= last; i++)
                        {
                            MoveSettingsList.GetMoveSettings(i).Path.Clear();
                        }

                        return;
                    }
                }
                else
                {
                    MoveUnits();
                }
            }
            else
            {
                MoveSettings moveSettings = MoveSettingsList.GetMoveSettings(CurrentMove);
                bool isSameX = moveSettings.Path.Count != 0;
                if (isSameX)
                {
                    PathStep path = moveSettings.Path[0];
                    int hexX = Creator.GetEngine().CombatMap.Mouse.HexX;
                    isSameX = path.Location.X == hexX;
                }

                bool isSameHex = isSameX;
                if (isSameHex)
                {
                    PathStep path = moveSettings.Path[0];
                    int hexY = Creator.GetEngine().CombatMap.Mouse.HexY;
                    isSameHex = path.Location.Y == hexY;
                }

                if (isSameHex && moveSettings.Path[0].Location.MapLevel == Creator.GetEngine().CombatMap.ViewMapLevel)
                {
                    MoveUnits();
                    return;
                }

                if (((TacticalBattleUnitHexSprite)MoveSettingsList.GetMoveSettings(CurrentMove).MoveObject!).Unit.GetLocked())
                {
                    MoveSettingsList.GetMoveSettings(CurrentMove).Path.Clear();
                }
                else
                {
                    CombatMap engineCombatMap = Creator.GetEngine().CombatMap;
                    int hexY = engineCombatMap.Mouse.HexY;
                    int hexX = engineCombatMap.Mouse.HexX;
                    CalculateMovePath(CurrentMove, hexX.TruncateToSByte(), hexY.TruncateToSByte(), mapLevel: engineCombatMap.ViewMapLevel.TruncateToSByte());
                }
            }
        }
        else
        {
            // With one selected unit that unit is the current one.
            if (TacticalBattleUnitHexSprite!.SelectedAbility == -1 && TacticalBattleUnitHexSprite.HexX == Creator.GetEngine().CombatMap.Mouse.HexX && TacticalBattleUnitHexSprite.HexY == Creator.GetEngine().CombatMap.Mouse.HexY)
            {
                int hexLevel = TacticalBattleUnitHexSprite.HexLevel;
                int hexY = TacticalBattleUnitHexSprite.HexY;
                int hexX = TacticalBattleUnitHexSprite.HexX;
                Creator.GetEngine().CombatMap.Selection.SelectLocationHex(hexX, hexY, hexLevel);
                return;
            }

            if (!TacticalBattleUnitHexSprite.Unit.GetLocked() && Creator.GetEngine().StrategicMap.TokenManager.PlayerReady(Creator.GetEngine().CombatMap.CurrentPlayer))
            {
                TacticalBattleUnitHexSprite unitHexSprite = TacticalBattleUnitHexSprite;
                if (AllPathsValid())
                {
                    MoveUnits();
                }
                else
                {
                    bool isSameX = RangedPath.Count > 0;
                    if (isSameX)
                    {
                        int hexX = Creator.GetEngine().CombatMap.Mouse.HexX;
                        isSameX = _targetX == hexX;
                    }

                    bool isSameHex = isSameX;
                    if (isSameHex)
                    {
                        int hexY = Creator.GetEngine().CombatMap.Mouse.HexY;
                        isSameHex = _targetY == hexY;
                    }

                    if (isSameHex)
                    {
                        if (unitHexSprite.AbilityRangedTacticalBattle(_targetX.TruncateToUInt16(), _targetY.TruncateToUInt16()))
                        {
                            RangedPath.Clear();
                            UpdateMoveCursor();
                        }
                    }
                    else
                    {
                        if (unitHexSprite.SelectedAbility == -1 && unitHexSprite.HexX == Creator.GetEngine().CombatMap.Mouse.HexX && unitHexSprite.HexY == Creator.GetEngine().CombatMap.Mouse.HexY)
                        {
                            int hexLevel = unitHexSprite.HexLevel;
                            int hexY = unitHexSprite.HexY;
                            int hexX = unitHexSprite.HexX;
                            Creator.GetEngine().CombatMap.Selection.SelectLocationHex(hexX, hexY, hexLevel);
                            return;
                        }

                        if (!unitHexSprite.Moving())
                        {
                            if (unitHexSprite.SelectedAbility == -1)
                            {
                                if (unitHexSprite.Unit.MovePoints > 0 && !unitHexSprite.Unit.GetLocked())
                                {
                                    CombatMap getExploredCombatMap = Creator.GetEngine().CombatMap;
                                    if (getExploredCombatMap.ExplorationEnabled)
                                    {
                                        int hexY = getExploredCombatMap.Mouse.HexY;
                                        int hexX = getExploredCombatMap.Mouse.HexX;
                                        if (!getExploredCombatMap.MapContainer.GetField(hexX, hexY, getExploredCombatMap.ViewMapLevel).GetExplored(getExploredCombatMap.SeatedPlayer))
                                        {
                                            return;
                                        }
                                    }

                                    int mouseHexY = getExploredCombatMap.Mouse.HexY;
                                    int mouseHexX = getExploredCombatMap.Mouse.HexX;
                                    CalculateMovePath(CurrentMove, mouseHexX.TruncateToSByte(), mouseHexY.TruncateToSByte(), mapLevel: 0);
                                }
                            }
                            else
                            {
                                BattleEffectType effectType = unitHexSprite.SelectedAbility == 52
                                    ? TacticalTables.SpellTypes[unitHexSprite.SelectedSpell]
                                    : TacticalTables.AbilityTypes[unitHexSprite.SelectedAbility];

                                switch (effectType)
                                {
                                    case BattleEffectType.None:
                                        _ = unitHexSprite.SelectAbility(-1);
                                        break;
                                    case BattleEffectType.Touch:
                                        if (Creator.GetEngine().CombatMap.ExplorationEnabled)
                                        {
                                            CombatMap getFieldCombatMap = Creator.GetEngine().CombatMap;
                                            int hexY = getFieldCombatMap.Mouse.HexY;
                                            int hexX = getFieldCombatMap.Mouse.HexX;
                                            if (!getFieldCombatMap.MapContainer.GetField(hexX, hexY, getFieldCombatMap.ViewMapLevel).GetExplored(getFieldCombatMap.SeatedPlayer))
                                            {
                                                return;
                                            }
                                        }

                                        if (!unitHexSprite.Unit.GetLocked())
                                        {
                                            CombatMap calculateMovePathCombatMap = Creator.GetEngine().CombatMap;
                                            int hexY = calculateMovePathCombatMap.Mouse.HexY;
                                            CalculateMovePath(0, calculateMovePathCombatMap.Mouse.HexX.TruncateToSByte(), hexY.TruncateToSByte(), mapLevel: 0);
                                        }

                                        break;
                                    case BattleEffectType.Arrow:
                                    case BattleEffectType.Rock:
                                    case BattleEffectType.Comet:
                                    case BattleEffectType.Breath:
                                    case BattleEffectType.CometBall:
                                    case BattleEffectType.Effect:
                                    case BattleEffectType.FBExplosion:
                                    case BattleEffectType.ScreenNESW:
                                    case BattleEffectType.ScreenNS:
                                    case BattleEffectType.Ray:
                                    case BattleEffectType.Chain:
                                    case BattleEffectType.Swarm:
                                    case BattleEffectType.ScreenSwarm:
                                    case BattleEffectType.SFOverlay:
                                    case BattleEffectType.DamLightning:
                                    case BattleEffectType.DamFire:
                                    case BattleEffectType.DamPoison:
                                    case BattleEffectType.DamMagic:
                                    case BattleEffectType.DamHoly:
                                    case BattleEffectType.DamDeath:
                                    case BattleEffectType.DamCold:
                                    case BattleEffectType.SacredWrath:
                                    case BattleEffectType.SWComet:
                                    case BattleEffectType.Dispel:
                                    case BattleEffectType.WallSmoke:
                                    case BattleEffectType.Blood:
                                    case BattleEffectType.AltArrow:
                                    case BattleEffectType.Tremors:
                                    case BattleEffectType.Geyser:
                                    case BattleEffectType.GeyserWater:
                                    case BattleEffectType.HailImpact:
                                    case BattleEffectType.Cloud:
                                    case BattleEffectType.CloudPuff:
                                    case BattleEffectType.HitGround:
                                    case BattleEffectType.HitWater:
                                    case BattleEffectType.HighPrayer:
                                    case BattleEffectType.PrayerGlow:
                                    case BattleEffectType.Resurrect:
                                    case BattleEffectType.FrostBeam:
                                    case BattleEffectType.Frost:
                                    case BattleEffectType.MindDecay:
                                    case BattleEffectType.DecayLeg:
                                    case BattleEffectType.ShockWave:
                                    case BattleEffectType.DecayComet:
                                    case BattleEffectType.SacFlame:
                                    case BattleEffectType.Winds:
                                    case BattleEffectType.SacFire:
                                    case BattleEffectType.BreathDam:
                                    default:
                                        {
                                            CombatMap calculateRangedPathCombatMap = Creator.GetEngine().CombatMap;
                                            int hexY = calculateRangedPathCombatMap.Mouse.HexY;
                                            CalculateRangedPath(calculateRangedPathCombatMap.Mouse.HexX.TruncateToSByte(), hexY.TruncateToSByte());
                                            if (RangedPath.Count > 0)
                                            {
                                                CombatMap findOwnedChildCombatMap = Creator.GetEngine().CombatMap;
                                                int mouseHexY = findOwnedChildCombatMap.Mouse.HexY;
                                                int hexX = findOwnedChildCombatMap.Mouse.HexX;
                                                MouseOverTarget = findOwnedChildCombatMap.MapContainer.MapLevels[0].Field[hexX, mouseHexY].FindOwnedChild<HexSprite>(TacticalBattleUnitHexSprite.ClassId);
                                                findOwnedChildCombatMap.OnMouseOverTargetChanged(MouseOverTarget);
                                            }
                                        }

                                        break;
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    // AoWTC.pas:3073
    public bool ValidMultiMoveSelection(MapField field)
    {
        sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(field.GetPlayer());
        return playerNumber == -1;
    }

    // AoWTC.pas:3259
    public void ActivateMoveSelection()
    {
        if (!Status.Contains(MoveSelectorStatuses.Activated))
        {
            Activate(Creator.GetEngine().CombatMap);
        }
    }

    // AoWTC.pas:3264
    public void DeactivateMoveSelection()
    {
        if (Status.Contains(MoveSelectorStatuses.Activated))
        {
            Deactivate();
            RangedPath.Clear();
            MoveSettingsList.Clear();
            Creator.GetEngine().CombatMap.MouseMoveEvent(this, e: EventArgs.Empty);
        }
    }

    // AoWTC.pas:3293
    public void Update()
    {
        if (TacticalBattleUnitHexSprite is not null)
        {
            _ = MoveControlSettings.MovePointTable;
            TacticalBattleUnitHexSprite.Unit.Troop.CreateMovePointTable(out MovePointTable movePointTable);
            MoveControlSettings.MovePointTable = movePointTable;
        }

        _pathInvalid = PathKinds.Ranged;
    }

    // AoWTC.pas:3300
    public void SetTacticalBattleUnitHexSprite(TacticalBattleUnitHexSprite unitHexSprite)
    {
        if (TacticalBattleUnitHexSprite != unitHexSprite)
        {
            if (MoveSettingsList.GetCount() <= 1)
            {
                Clear();
                if (unitHexSprite is not null && unitHexSprite.Unit.GetPlayer() == Creator.GetEngine().CombatMap.SeatedPlayer)
                {
                    ActivateMoveSelection();
                    _ = AddUnit(unitHexSprite);
                    SetCurrentMove(0);
                    Update();
                }
                else
                {
                    DeactivateMoveSelection();
                }

                RangedPath.Clear();
                UpdateMoveCursor();
            }
        }
    }

    // AoWTC.pas:3325
    public void Select(TacticalBattleUnitHexSprite unitHexSprite)
    {
        Creator.GetEngine().CombatMap.Selection.UnselectLocation();
        if (unitHexSprite is not null)
        {
            Creator.GetEngine().CombatMap.Selection.SelectLocationHexSprite(unitHexSprite);
        }
    }

    // AoWTC.pas:3331
    public void DeactivateRangedPath()
    {
        if (RangedPathHexSprite.Selection is not null)
        {
            _ = Creator.GetEngine().CombatMap.DynamicFixedVisibleHexSprite.RemoveChild(RangedPathHexSprite);
            RangedPathHexSprite.Selection = null;
        }
    }

    private static bool SetupMultiTacticalBattleUnitMove(MoveSettingsList moves)
    {
        bool canMove = moves.Count != 0;
        if (canMove)
        {
            sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(((TacticalBattleUnitHexSprite)moves.GetMoveSettings(0).MoveObject!).Unit.GetPlayer());
            canMove = moves.GetEngine().StrategicMap.TokenManager.PlayerReady(PlayerId.FromOriginal(playerNumber));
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
                moves.CalculateMovePositions(ValidateTacticalBattleMovePosition);
                int laterIndex = 1;
                for (int lastIndex = moves.Count - 1; laterIndex <= lastIndex; laterIndex++)
                {
                    for (int earlierIndex = 0; earlierIndex <= laterIndex - 1; earlierIndex++)
                    {
                        MoveSettings earlierSettings = moves.GetMoveSettings(earlierIndex);
                        MoveSettings laterSettings = moves.GetMoveSettings(laterIndex);
                        if (earlierSettings.Path.Count > laterSettings.Path.Count)
                        {
                            moves.ExchangeChildren(laterIndex, second: earlierIndex);
                        }
                    }
                }
                int settingsIndex = 0;
                for (int lastSettingsIndex = moves.Count - 1; settingsIndex <= lastSettingsIndex; settingsIndex++)
                {
                    MoveSettings currentSettings = moves.GetMoveSettings(settingsIndex);
                    if (currentSettings.MovePosition < currentSettings.Path.Count - 1)
                    {
                        movePath.Clear();
                        int pathIndex = currentSettings.MovePosition;
                        for (int lastPathIndex = currentSettings.Path.Count - 1; pathIndex <= lastPathIndex; pathIndex++)
                        {
                            _ = movePath.Add(currentSettings.Path[pathIndex]);
                        }
                        bool isMoveReady = false;
                        CombatMoveTokenEvent combatMoveTokenEvent = RefCountedInitialization.Run(
                            () => new CombatMoveTokenEvent(null),
                            initialize: built =>
                            {
                                built.Holder = moves;
                                isMoveReady = built.Setup(((TacticalBattleUnitHexSprite)currentSettings.MoveObject!).Unit, path: movePath);
                            });
                        RefCountedInitialization.HandOffAndRelease(combatMoveTokenEvent, handOff: () =>
                        {
                            if (isMoveReady)
                            {
                                multiMoveTokenEvent.Events.Add(combatMoveTokenEvent);
                            }
                        });
                    }
                }
                if (multiMoveTokenEvent.Events.Count != 0)
                {
                    sbyte tokenPlayerNumber = (sbyte)PlayerIdExtensions.ToOriginal(((TacticalBattleUnitHexSprite)moves.GetMoveSettings(0).MoveObject!).Unit.GetPlayer());
                    moves.GetEngine().StrategicMap.TokenManager.GetTokenControl(PlayerId.FromOriginal(tokenPlayerNumber)).AddEvent(multiMoveTokenEvent);
                    isStarted = true;
                }
                else
                {
                    isStarted = false;
                }
            });
            movePath.Dispose();
            int clearedIndex = 0;
            CombatMap combatMap = moves.GetEngine().CombatMap;
            for (int lastClearedIndex = combatMap.UnitSelection.MoveSettingsList.Count - 1; clearedIndex <= lastClearedIndex; clearedIndex++)
            {
                MoveSettings clearedSettings = combatMap.UnitSelection.MoveSettingsList.GetMoveSettings(clearedIndex);
                clearedSettings.Path.Clear();
            }
        }
        else
        {
            isStarted = false;
        }
        return isStarted;
    }

    private static bool ValidateTacticalBattleMovePosition(MoveSettingsList moves, int index)
    {
        bool isValid = true;
        if (isValid)
        {
            for (int otherIndex = moves.Count - 1; otherIndex >= 0; otherIndex--)
            {
                if (otherIndex != index)
                {
                    MoveSettings otherSettings = moves.GetMoveSettings(otherIndex);
                    bool isBlocked = otherSettings.Valid && moves.GetMoveSettings(index).GetMovePrio() >= otherSettings.GetMovePrio();
                    if (isBlocked)
                    {
                        MapCoordinate moveLocation = moves.GetMoveSettings(index).MoveLocation;
                        isBlocked = otherSettings.MoveLocation == moveLocation;
                    }
                    if (isBlocked)
                    {
                        isValid = false;
                    }
                }
            }
        }
        return isValid;
    }

    [Flags]
    public enum PathKinds : byte
    {
        None = 0,
        Move = 1 << 0,
        Ranged = 1 << 1,
    }
}
