// Translated from AoWE.pas.
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Aow.Engine.Nodes;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.World.Map;
using Aow.Graphics;
using Aow.Rtl;
namespace Aow.Game.World.Movement;

public class MoveSelector : IDisposable
{
    // Structur.PAS:4109
    // control settings, moves, current move, map, status
    public MoveSelector(EngineObject creator)
    {
        Creator = creator;
        MoveControlSettings = CreateMoveControlSettings();
        MoveSettingsList = new MoveSettingsList(null) { Holder = Creator.CreationHolder() };
        CurrentMove = -1;
        Map = null;
    }

    // The node that created this selector. It and the nodes it creates reach the engine through it.
    public EngineObject Creator { get; }

    public MoveControlSettings MoveControlSettings { get; }
    public MoveSettingsList MoveSettingsList { get; }
    public int CurrentMove { get; protected set; }
    // Activate sets the map and Deactivate clears it. The mouse and the path calculation of an active
    // selector read it. Another reader asks MapOrNull.
    [AllowNull]
    public GameMap Map { get => field!; private set; }
    public GameMap? MapOrNull => Map;
    public MoveSelectorStatuses Status { get; private set; }

    // Structur.PAS:4118
    public virtual void Dispose()
    {
        Clear();
        _ = MoveControlSettings.Release();
        MoveSettingsList.Dispose();
    }

    // Structur.PAS:4192
    public virtual void MouseMoveEvent(object? sender, EventArgs e) => UpdateMoveCursor();

    // Structur.PAS:4214
    public virtual void MouseDownEvent(object? sender, EventArgs e)
    {
        HexSpriteMapMouse mouse = Map.Mouse;
        object? capture = mouse.Capture;
        if ((capture != this && capture != Creator.GetEngine().StrategicMap.TargetSelection) || mouse.Button == MouseButton.Right)
        {
            Unselect();
        }
        else
        {
            HexSpriteMapMouse hexSpriteMapMouse = Map.Mouse;
            if (capture == this && hexSpriteMapMouse.Button == MouseButton.Left)
            {
                int hexY = Map.Mouse.HexY;
                SelectPath(hexSpriteMapMouse.HexX.TruncateToSByte(), hexY.TruncateToSByte(), mapLevel: Map.ViewMapLevel.TruncateToSByte());
            }
        }
    }

    // Structur.PAS:4197
    public virtual void CalculateMovePath(int index, int x, int y, int mapLevel)
    {
    }

    // Structur.PAS:4189
    public virtual void UpdateMoveCursor()
    {
    }

    // Structur.PAS:4126
    public virtual MoveControlSettings CreateMoveControlSettings() => new(null) { Holder = Creator.CreationHolder() };

    // Structur.PAS:4138
    public virtual void SetCurrentMove(int moveIndex) => CurrentMove = moveIndex;

    // One entry is the current one and no entry deactivates the selector, so the mouse
    // capture never stays with a selector that has nothing current. A group keeps the
    // original current state. This runs once at the end of an operation that changes
    // the selection, never inside the list primitives.
    protected virtual void NormalizeSelection()
    {
        if (MoveSettingsList.Count == 0)
        {
            Deactivate();
        }
        else if (MoveSettingsList.Count == 1 && CurrentMove != 0)
        {
            SetCurrentMove(0);
        }
    }

    // Structur.PAS:4200
    public virtual void SelectPath(int x, int y, int mapLevel)
    {
        // Off-map y == -1 skips GetField (docs/specs/deviations.md section 80).
        if (CurrentMove != -1 && x != -1 && y != -1)
        {
            MoveSettings moveSettings = MoveSettingsList.GetMoveSettings(CurrentMove);
            if (moveSettings.Path.Count != 0 && moveSettings.Path[0].Location.X == x && moveSettings.Path[0].Location.Y == y && moveSettings.Path[0].Location.MapLevel == mapLevel)
            {
                ExecuteMove();
            }
            else
            {
                if (ValidateSelection(Map.MapContainer.GetField(x, y, mapLevel)))
                {
                    CalculateMovePath(CurrentMove, x, y, mapLevel);
                }
                else
                {
                    moveSettings.Path.Clear();
                }
            }
        }
    }

    // Structur.PAS:4143
    public virtual void Unselect()
    {
        Deactivate();
        Clear();
    }

    // Structur.PAS:4149
    public virtual bool ValidateSelection(MapField field) => true;

    // Structur.PAS:4154
    public virtual void ExecuteMove()
    {
    }

    // Structur.PAS:4225
    public virtual void Activate(GameMap? map)
    {
        if (Status.Contains(MoveSelectorStatuses.Activated))
        {
            Deactivate();
        }

        Map = map;
        bool isComplete = false;
        try
        {
            Map.Mouse.SetCapture(this);
            Map.Mouse.ButtonPressed += MouseDownEvent;
            Map.Mouse.Moved += MouseMoveEvent;
            Map.Mouse.CaptureChanged += MouseDownEvent;
            Map.Mouse.CursorMode = 256;
            UpdateMoveCursor();
            Status |= MoveSelectorStatuses.Activated;
            Map.ShowHexSelector();
            isComplete = true;
        }
        finally
        {
            // A selector that did not start gives the mouse back (deviations.md section 272).
            if (!isComplete)
            {
                Status |= MoveSelectorStatuses.Activated;
                TeardownSequence.RunRelease("move selector", release: Deactivate);
            }
        }
    }

    // Structur.PAS:4239
    public virtual void Deactivate()
    {
        if (Status.Contains(MoveSelectorStatuses.Activated))
        {
            Status &= ~MoveSelectorStatuses.Activated;
            Map.Mouse.ButtonPressed -= MouseDownEvent;
            Map.Mouse.Moved -= MouseMoveEvent;
            Map.Mouse.CaptureChanged -= MouseDownEvent;
            TeardownSequence teardown = new();
            teardown.Step("mouse capture", step: ReleaseCapture);
            teardown.Step("hex selector", step: Map.HideHexSelector);
            teardown.Step("move cursor", step: UpdateMoveCursor);
            teardown.Finish();
        }
    }

    private void ReleaseCapture()
    {
        if (Map.Mouse.Capture == this)
        {
            Map.Mouse.SetCapture(null);
        }
    }

    // Structur.PAS:4253
    public virtual void ShowMovePaths(in LockedSurface surface)
    {
        if (Status.Contains(MoveSelectorStatuses.Activated) && MoveSettingsList.Count != 0)
        {
            int maxX = Map.ViewHexX + Map.ViewWidthHex - 1;
            int maxY = Map.ViewHexY + Map.ViewHeightHex - 1;

            for (int moveIndex = 0, last = MoveSettingsList.Count - 1; moveIndex <= last; moveIndex++)
            {
                MoveSettings settings = MoveSettingsList.GetMoveSettings(moveIndex);
                int pointsLeft = settings.PathMovePoints;
                int pixelX;
                int pixelY;
                MapField mapField;
                if (settings.Path.Count > 1)
                {
                    int stepIndex = 0;
                    int limit = settings.Path.Count - 2;
                    int imageIndex;
                    for (; stepIndex <= limit; stepIndex += 1)
                    {
                        if (settings.Path[stepIndex].Location.X >= Map.ViewHexX && settings.Path[stepIndex].Location.X <= maxX && settings.Path[stepIndex].Location.Y >= Map.ViewHexY && settings.Path[stepIndex].Location.Y <= maxY && settings.Path[stepIndex].Location.MapLevel == Map.ViewMapLevel)
                        {
                            int hexX = settings.Path[stepIndex].Location.X;
                            int hexY = settings.Path[stepIndex].Location.Y;
                            int nextHexX = settings.Path[stepIndex + 1].Location.X;
                            int nextHexY = settings.Path[stepIndex + 1].Location.Y;
                            if (HexGeometry.DeltaHexToRadius(hexX, hexY, nextHexX, nextHexY) == 1)
                            {
                                int direction = HexGeometry.DeltaHexToHexNumberFast(hexX, hexY, nextHexX, nextHexY);
                                if (direction != 0)
                                {
                                    imageIndex = pointsLeft <= settings.MovePoints ? direction + 34 : direction + 41;

                                    HexGeometry.HexToPixel(hexX, hexY, out pixelX, out pixelY);
                                    if (CurrentMove == moveIndex || CurrentMove == -1)
                                    {
                                        ImageDraw.Required(Creator.GetEngine().GamePack.CursorImages, index: imageIndex).Show(pixelX - Map.ViewPixelX - 8, pixelY - Map.ViewPixelY - 8, lockedSurface: surface);
                                    }
                                    else
                                    {
                                        ImageDraw.Required(Creator.GetEngine().GamePack.CursorImages, index: imageIndex).ShowTransparent(pixelX - Map.ViewPixelX - 8, pixelY - Map.ViewPixelY - 8, lockedSurface: surface);
                                    }
                                }
                            }
                            else
                            {
                                if (CurrentMove == moveIndex)
                                {
                                    imageIndex = pointsLeft <= settings.MovePoints ? 41 : 48;

                                    HexGeometry.HexToPixel(hexX, hexY, out pixelX, out pixelY);
                                    GamePack gamePack = Creator.GetEngine().GamePack;
                                    ImageDraw.Required(gamePack.CursorImages, index: imageIndex).Show(pixelX - Map.ViewPixelX - 8, pixelY - Map.ViewPixelY - 8, lockedSurface: surface);
                                    if (pointsLeft - settings.Path[stepIndex].MoveCost != 0 && settings.Path[stepIndex + 1].Location.MapLevel == Map.ViewMapLevel)
                                    {
                                        imageIndex = pointsLeft - settings.Path[stepIndex].MoveCost <= settings.MovePoints ? 41 : 48;

                                        HexGeometry.HexToPixel(nextHexX, nextHexY, out pixelX, out pixelY);
                                        ImageDraw.Required(gamePack.CursorImages, index: imageIndex).Show(pixelX - Map.ViewPixelX - 8, pixelY - Map.ViewPixelY - 8, lockedSurface: surface);
                                    }
                                }
                                else
                                {
                                    imageIndex = pointsLeft <= settings.MovePoints ? 41 : 48;

                                    HexGeometry.HexToPixel(hexX, hexY, out pixelX, out pixelY);
                                    GamePack gamePack = Creator.GetEngine().GamePack;
                                    ImageDraw.Required(gamePack.CursorImages, index: imageIndex).ShowTransparent(pixelX - Map.ViewPixelX - 8, pixelY - Map.ViewPixelY - 8, lockedSurface: surface);
                                    imageIndex = pointsLeft - settings.Path[stepIndex].MoveCost <= settings.MovePoints ? 41 : 48;

                                    HexGeometry.HexToPixel(nextHexX, nextHexY, out pixelX, out pixelY);
                                    ImageDraw.Required(gamePack.CursorImages, index: imageIndex).ShowTransparent(pixelX - Map.ViewPixelX - 8, pixelY - Map.ViewPixelY - 8, lockedSurface: surface);
                                }
                            }
                        }

                        pointsLeft -= settings.Path[stepIndex].MoveCost;
                    }

                    if (settings.Path[0].Location.X >= Map.ViewHexX && settings.Path[0].Location.X <= maxX && settings.Path[0].Location.Y >= Map.ViewHexY && settings.Path[0].Location.Y <= maxY && settings.Path[0].Location.MapLevel == Map.ViewMapLevel)
                    {
                        PathStep stepForLevel = settings.Path[0];
                        PathStep stepForY = settings.Path[0];
                        PathStep stepForX = settings.Path[0];
                        mapField = Map.MapContainer.GetField(stepForX.Location.X, stepForY.Location.Y, stepForLevel.Location.MapLevel);
                        HexGeometry.HexToPixel(mapField.HexX, mapField.HexY, out pixelX, out pixelY);
                        pixelX = pixelX - Map.ViewPixelX - 8;
                        pixelY = pixelY - Map.ViewPixelY - 8;
                        if (settings.PathMovePoints <= settings.MovePoints)
                        {
                            imageIndex = 41;
                            if (CurrentMove == moveIndex || CurrentMove == -1)
                            {
                                ImageDraw.Required(Creator.GetEngine().GamePack.CursorImages, index: imageIndex).Show(pixelX, pixelY, lockedSurface: surface);
                            }
                            else
                            {
                                ImageDraw.Required(Creator.GetEngine().GamePack.CursorImages, index: imageIndex).ShowTransparent(pixelX, pixelY, lockedSurface: surface);
                            }
                        }
                        else
                        {
                            imageIndex = 48;
                            ImageDraw.Required(Creator.GetEngine().GamePack.CursorImages, index: imageIndex).Show(pixelX, pixelY, lockedSurface: surface);
                            // Structur.PAS ShowMovePaths. The original sets the font color and divides before it
                            // tests the font for nil, so that test never finds a missing font.
                            Creator.GetEngine().CombatFont.Color = Color.Black;
                            int turns = ((settings.PathMovePoints - settings.MovePoints - 1) / settings.Moves) + 1;
                            Creator.GetEngine().CombatFont.SetTextCentered(pixelX + 25, pixelY + 9, text: turns.ToString(CultureInfo.InvariantCulture), lockedSurface: surface);
                        }
                    }

                    if (settings.MovePoints < settings.PathMovePoints)
                    {
                        stepIndex = settings.Path.MovePointsToPosition(settings.MovePoints);
                        if (stepIndex > 0 && stepIndex < settings.Path.Count - 1 && settings.Path[stepIndex].Location.X >= Map.ViewHexX && settings.Path[stepIndex].Location.X <= maxX && settings.Path[stepIndex].Location.Y >= Map.ViewHexY && settings.Path[stepIndex].Location.Y <= maxY && settings.Path[stepIndex].Location.MapLevel == Map.ViewMapLevel)
                        {
                            PathStep stepForY = settings.Path[stepIndex];
                            HexGeometry.HexToPixel(settings.Path[stepIndex].Location.X, stepForY.Location.Y, out pixelX, out pixelY);
                            pixelX = pixelX - Map.ViewPixelX - 8;
                            pixelY = pixelY - Map.ViewPixelY - 8;
                            imageIndex = 41;
                            if (CurrentMove == moveIndex || CurrentMove == -1)
                            {
                                ImageDraw.Required(Creator.GetEngine().GamePack.CursorImages, index: imageIndex).Show(pixelX, pixelY, lockedSurface: surface);
                            }
                            else
                            {
                                ImageDraw.Required(Creator.GetEngine().GamePack.CursorImages, index: imageIndex).ShowTransparent(pixelX, pixelY, lockedSurface: surface);
                            }
                        }
                    }
                }
                else
                {
                    if (settings.Path.Count == 1 && Creator.GetEngine().StrategicMap.Combat is not null)
                    {
                        PathStep stepForLevel = settings.Path[0];
                        PathStep stepForY = settings.Path[0];
                        PathStep stepForX = settings.Path[0];
                        mapField = Map.MapContainer.GetField(stepForX.Location.X, stepForY.Location.Y, stepForLevel.Location.MapLevel);
                        HexGeometry.HexToPixel(mapField.HexX, mapField.HexY, out pixelX, out pixelY);
                        pixelX = pixelX - Map.ViewPixelX - 8;
                        pixelY = pixelY - Map.ViewPixelY - 8;
                        ImageDraw.Required(Creator.GetEngine().GamePack.CursorImages, index: 41).Show(pixelX, pixelY, lockedSurface: surface);
                    }
                }
            }
        }
    }

    // Structur.PAS:4131
    public void Clear()
    {
        MoveControlSettings.Clear();
        MoveSettingsList.Clear();
        CurrentMove = -1;
    }

    // Structur.PAS:4157
    public int AddMoveObject(HexSprite? moveObject)
    {
        MoveSettings settings = new(null)
        {
            Holder = Creator.CreationHolder(),
            MoveObject = moveObject
        };
        settings.SetOwner(MoveSettingsList);
        return MoveSettingsList.Count - 1;
    }

    // Structur.PAS:4167
    public void DeleteMoveObject(int index)
    {
        object? objectValue = CurrentMove != -1 ? MoveSettingsList.GetMoveSettings(CurrentMove).MoveObject : null;
        (MoveSettingsList[index] as IDisposable)?.Dispose();
        if (objectValue is not null)
        {
            index = MoveSettingsList.IndexOfMoveObject(objectValue);
            if (index == -1)
            {
                SetCurrentMove(MoveSettingsList.Count - 1);
            }
            else
            {
                SetCurrentMove(index);
            }
        }
    }

    // An entry leaves by the sprite it holds. A removal is a complete operation, so it
    // ends with the selection rule: a death or a leaving unit promotes a survivor or
    // deactivates an empty selector.
    public void RemoveMoveObject(HexSprite? moveObject)
    {
        int index = MoveSettingsList.IndexOfMoveObject(moveObject);
        if (index != -1)
        {
            DeleteMoveObject(index);
            NormalizeSelection();
        }
    }

    // Structur.PAS:4183
    public void DeleteMoves()
    {
        while (MoveSettingsList.Count != 0)
        {
            DeleteMoveObject(MoveSettingsList.Count - 1);
        }
    }
}
