using System.Diagnostics.CodeAnalysis;

// Issue 685 moves these three sites to a finally block. Their attributes go with that change.
[assembly: SuppressMessage("Reliability", "AOW0006:A raised count is given back in a finally block or by a holder", Justification = "Issue 685 lowers the synchronized section in a finally block.", Scope = "member", Target = "~M:Aow.Game.Commands.ArmyCombatMoveTokenEvent.CombatExecuted(Aow.Game.Combat.Battle)")]
[assembly: SuppressMessage("Reliability", "AOW0006:A raised count is given back in a finally block or by a holder", Justification = "Issue 685 ends the update of the new army in a finally block.", Scope = "member", Target = "~M:Aow.Game.Units.Army.MakeIndependent(System.Int32,Aow.Game.Units.ArmyHSList)")]
[assembly: SuppressMessage("Reliability", "AOW0006:A raised count is given back in a finally block or by a holder", Justification = "Issue 685 owns the update of an army.", Scope = "member", Target = "~M:Aow.Game.Units.Army.Update")]

// This one stays. The window that opens here gives the lock back when the player closes it.
[assembly: SuppressMessage("Reliability", "AOW0006:A raised count is given back in a finally block or by a holder", Justification = "RestoreHotSeatModeCallback gives the lock back, and the catch block does when the window fails.", Scope = "member", Target = "~M:Aow.Game.Commands.ArmyCombatMoveTokenEvent.ExecuteCombat")]
