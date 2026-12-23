// Translated from AoWE.pas.
using Aow.Game.Combat;

namespace Aow.Game.Events;

public delegate void ValidateTargetEvent(TargetSelectionControl targetSelection, sbyte targetX, sbyte targetY, sbyte targetLevel, ref bool isValid);
