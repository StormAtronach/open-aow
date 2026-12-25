using System.Diagnostics.CodeAnalysis;

// This one stays. The window that opens here gives the lock back when the player closes it.
[assembly: SuppressMessage("Reliability", "AOW0006:A raised count is given back in a finally block or by a holder", Justification = "RestoreHotSeatModeCallback gives the lock back, and the catch block does when the window fails.", Scope = "member", Target = "~M:Aow.Game.Commands.ArmyCombatMoveTokenEvent.ExecuteCombat")]
