// Translated from AoWE.pas.

using Aow.Engine.Nodes;

using Aow.Game.Draw;

using Aow.Game.Draw.Images;

using Aow.Game.Events;

using Aow.Game.Magic.Abilities;

using Aow.Game.Units;

using Aow.Game.World.Map;

using Aow.Rtl;

namespace Aow.Game.Combat;

// { Interface declaration run owned by P1. }
// Structur.PAS:3785
// images, HNs, status, mode, callbacks, range, source coordinates, source, change events,
// change, target, text, title, cancel text, images
public sealed class TargetSelectionControl(EngineObject creator) : IDisposable
{
    // The strategic map that owns this control. Its engine holds the map and the pack the control reads.
    public EngineObject Creator { get; } = creator;

    public CustomImageLibrary? ImageLibrary { get; private set; }
    public List<sbyte> HexNumbers { get; private set; } = [];
    public TargetSelectionStatuses Status { get; set; }
    public TargetSelectionModes TargetMode { get; set; }

    private ShowTargetSelectionEvent? _show;

    internal void SetShowHandler(ShowTargetSelectionEvent handler) => _show = handler;

    private ValidateTargetEvent? _validateTarget;

    internal void SetValidateTargetHandler(ValidateTargetEvent handler) => _validateTarget = handler;

    public int Range { get; set; }
    public MapCoordinate SourceLocation { get; set; }
    public object? Source { get; set; }

    public event EventHandler<TargetSelectionChangedEventArgs>? Changed;

    // CityTargetSpell refuses a second listener, as the original read the count of the change list.
    internal int ChangedHandlerCount => Changed?.GetInvocationList().Length ?? 0;
    public MapCoordinate Target { get; private set; }
    public DelphiStringCollection Text { get; } = new DelphiStringList();
    public string Title { get; set; } = "";
    public string CancelText { get; set; } = "";
    public int SourceUnitId { get; set; }
    public LibraryImage? SourceImage { get; set; }
    public LibraryImage? ValidTargetImage { get; set; }
    public LibraryImage? InvalidTargetImage { get; set; }

    // Structur.PAS:3793
    public void Dispose()
    {
        Changed = null;
        // Nothing reads the hexes of a disposed control.
        HexNumbers = null!;
        if (ImageLibrary is not null)
        {
            // { Original links the image library again when destroying the control. }
            _ = Creator.GetEngine().GamePack.ImageLibraryManager.LinkToImageLibrary(ImageLibraryManagerCategories.Disk, fileName: "TARGHEX.ILB");
            ImageLibrary = null;
        }
    }

    // Structur.PAS:3809
    public void TriggerOnChangeEvent(TargetSelectionChange change) => Changed?.Invoke(this, new TargetSelectionChangedEventArgs { Change = change });

    // Structur.PAS:3816
    public void DeselectHexSprite(object? sender, GameMapEventArgs e)
    {
        if (Status.Contains(TargetSelectionStatuses.Activated))
        {
            Deactivate();
        }
    }

    // Structur.PAS:3821
    public void MouseDownEvent(object? sender, EventArgs e)
    {
        GameEngine engine = Creator.GetEngine();
        if (Status.Contains(TargetSelectionStatuses.Activated))
        {
            StrategicMap strategicMap = engine.StrategicMap;
            if (strategicMap.Mouse.Capture != this || strategicMap.Mouse.Button == MouseButton.Right)
            {
                Deactivate();
                engine.StrategicMap.SelectedArmy.IgnoreMouseDown = true;
            }
            else
            {
                HexSpriteMapMouse mouse = engine.StrategicMap.Mouse;
                if (mouse.Capture == this && mouse.Button == MouseButton.Left)
                {
                    if (ValidTarget(Target.X, Target.Y, mapLevel: Target.MapLevel))
                    {
                        TriggerOnChangeEvent(TargetSelectionChange.Selected);
                        if (!Status.Contains(TargetSelectionStatuses.Activated))
                        {
                            engine.StrategicMap.SelectedArmy.IgnoreMouseDown = true;
                        }
                    }
                }
            }
        }
    }

    // Structur.PAS:3845
    public bool ValidTarget(int x, int y, int mapLevel)
    {
        bool result;
        if (x != -1 && y != -1)
        {
            result = !TargetMode.Contains(TargetSelectionModes.ValidateDistance) || HexGeometry.DeltaHexToRadius(SourceLocation.X, SourceLocation.Y, x, y) <= Range;

            if (TargetMode.Contains(TargetSelectionModes.FixedLevel))
            {
                result = result && mapLevel == SourceLocation.MapLevel;
            }

            MapField mapField = Creator.GetEngine().StrategicMap.MapContainer.GetField(x, y, mapLevel);
            result = result && mapField.TerrainNumber != TerrainType.Border.ToOriginal();
            if (result && _validateTarget is not null)
            {
                _validateTarget(this, (sbyte)x, (sbyte)y, targetLevel: (sbyte)mapLevel, isValid: ref result);
            }
        }
        else
        {
            result = false;
        }

        return result;
    }

    // Structur.PAS:3862
    public void NewFrameEvent(object? sender, EventArgs e)
    {
        GameEngine engine = Creator.GetEngine();
        if (Status.Contains(TargetSelectionStatuses.Activated))
        {
            if (Status.Contains(TargetSelectionStatuses.Visible))
            {
                StrategicMap strategicMap = engine.StrategicMap;
                strategicMap.Mouse.SetCursor(110 + ((strategicMap.Frame >>> 2) % 10));
                strategicMap.Mouse.CursorVisible = true;
            }
            else
            {
                StrategicMap engineStrategicMap = engine.StrategicMap;
                engineStrategicMap.Mouse.SetCursor(120);
                engineStrategicMap.Mouse.CursorVisible = false;
            }
        }
    }

    // Structur.PAS:3877
    public void MouseMoveEvent(object? sender, EventArgs e)
    {
        if (Status.Contains(TargetSelectionStatuses.Activated))
        {
            StrategicMap strategicMap = Creator.GetEngine().StrategicMap;
            Target = new MapCoordinate((sbyte)strategicMap.Mouse.HexX, (sbyte)strategicMap.Mouse.HexY, (sbyte)strategicMap.ViewMapLevel);
            bool isValidTarget = strategicMap.Mouse.HexX != -1 && strategicMap.Mouse.HexY != -1;
            if (isValidTarget)
            {
                int hexY = strategicMap.Mouse.HexY;
                isValidTarget = ValidTarget(strategicMap.Mouse.HexX.TruncateToSByte(), hexY.TruncateToSByte(), mapLevel: strategicMap.ViewMapLevel.TruncateToSByte());
            }

            Status = isValidTarget
                ? Status | TargetSelectionStatuses.Visible
                : Status & ~TargetSelectionStatuses.Visible;
        }
    }

    // Structur.PAS:3891
    public void ShowSelection(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        if (Status.Contains(TargetSelectionStatuses.Activated) && Target.X != -1 && Status.Contains(TargetSelectionStatuses.Visible))
        {
            HexGeometry.HexToPixel(Target.X, Target.Y, out int x, out int y);
            x -= pixelXSurface;
            y -= pixelYSurface;
            int deltaX = default;
            int deltaY = default;
            for (int hexNumber = 0, last = HexNumbers.Count - 1; hexNumber <= last; hexNumber++)
            {
                if (HexNumbers[hexNumber] >= 0)
                {
                    HexGeometry.HexNumberToPixel(hexNumber, ref deltaX, ref deltaY);
                    int pixelX = x + deltaX;
                    int pixelY = y + deltaY;
                    if (TargetMode.Contains(TargetSelectionModes.OwnerDraw))
                    {
                        _show?.Invoke(this, hexNumber: hexNumber, pixelX, pixelY, surface: lockedSurface);
                    }
                    else
                    {
                        int imageIndex = HexNumbers[hexNumber];
                        ImageDraw.Required(ImageLibrary, index: imageIndex).Show(pixelX - 8, pixelY, lockedSurface);
                    }
                }
            }
        }
    }

    // Structur.PAS:3915
    public void Initialize(object source)
    {
        ImageLibrary ??= Creator.GetEngine().GamePack.ImageLibraryManager.LinkToImageLibrary(ImageLibraryManagerCategories.Disk, fileName: "TARGHEX.ILB");

        if (!Status.Contains(TargetSelectionStatuses.Activated))
        {
            HexNumbers.Clear();
            Source = source;
            TargetMode = TargetSelectionModes.FixedLevel;
        }
        else
        {
            throw new InvalidOperationException("please deactivate before initializing (TTargetSelectionControl)");
        }
    }

    // Structur.PAS:3928
    public void Activate()
    {
        GameEngine engine = Creator.GetEngine();
        if (!Status.Contains(TargetSelectionStatuses.Activated))
        {
            Status |= TargetSelectionStatuses.Activated;
            StrategicMap strategicMap = engine.StrategicMap;
            // Deactivate gives this lock back once, because it runs once per activated status.
            strategicMap.Keyboard.Lock();
            bool isComplete = false;
            try
            {
                strategicMap.Mouse.SetCapture(this);
                strategicMap.Mouse.ButtonPressed += MouseDownEvent;
                strategicMap.Mouse.Moved += MouseMoveEvent;
                strategicMap.FrameStarted += NewFrameEvent;
                strategicMap.Selection.Deselected += DeselectHexSprite;
                strategicMap.Mouse.CursorMode = 256;
                TriggerOnChangeEvent(TargetSelectionChange.Activated);
                MouseMoveEvent(this, e: EventArgs.Empty);
                isComplete = true;
            }
            finally
            {
                // A choice that did not start gives the mouse and the keyboard back (deviations.md section 272).
                if (!isComplete)
                {
                    TeardownSequence.RunRelease("target selection", release: Deactivate);
                }
            }
        }
        else
        {
            throw new InvalidOperationException("Already activated");
        }
    }

    // Structur.PAS:3946
    public void Deactivate()
    {
        GameEngine engine = Creator.GetEngine();
        if (Status.Contains(TargetSelectionStatuses.Activated))
        {
            Status &= ~TargetSelectionStatuses.Activated;
            StrategicMap strategicMap = engine.StrategicMap;
            strategicMap.Mouse.ButtonPressed -= MouseDownEvent;
            strategicMap.Mouse.Moved -= MouseMoveEvent;
            strategicMap.FrameStarted -= NewFrameEvent;
            strategicMap.Selection.Deselected -= DeselectHexSprite;
            // Each step runs, so a window that throws at the selection leaves neither the keyboard locked nor
            // the event of this choice open (deviations.md section 272).
            TeardownSequence teardown = new();
            teardown.Step("mouse capture", step: () => ReleaseCapture(strategicMap));
            teardown.Step("keyboard lock", step: strategicMap.Keyboard.Unlock);
            teardown.Step("deactivated event", step: () => TriggerOnChangeEvent(TargetSelectionChange.Deactivated));
            Source = null;
            _show = null;
            _validateTarget = null;
            teardown.Finish();
        }
    }

    private void ReleaseCapture(StrategicMap strategicMap)
    {
        if (strategicMap.Mouse.Capture == this)
        {
            if (strategicMap.SelectedArmy.ArmyHexSprite is { } armyHexSprite)
            {
                strategicMap.Mouse.SetCapture(null);
                strategicMap.Selection.UnselectLocation();
                strategicMap.Selection.SelectLocationHexSprite(armyHexSprite);
            }
            else
            {
                strategicMap.Mouse.SetCapture(null);
            }
        }
    }

    // Structur.PAS:3974
    public void UnitChanged(object? sender, TroopEventArgs e)
    {
        // UnitChanged receives the typed TroopEventArgs payload and deactivates when the killed troop is the selection source.
        if (Status.Contains(TargetSelectionStatuses.Activated) && Source is not null && e.Troop == Source && e.Troop.UnitStatus.Contains(UnitStatuses.Killed))
        {
            Deactivate();
        }
    }
}
