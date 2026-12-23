// Translated from AoWE.pas.
using Aow.Game.Combat;

using Aow.Game.Draw;

namespace Aow.Game.Events;

public delegate void ShowTargetSelectionEvent(TargetSelectionControl targetSelection, int hexNumber, int surfaceX, int surfaceY, in LockedSurface surface);
