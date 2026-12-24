#nullable enable

namespace Aow.Game.UI.Dialogs;

// A command of the seated player. The task bar stays up while the seat is empty, so each
// handler of that player returns before it reads the seat.
internal static class SeatedCommand
{
    internal static bool Available(UIContext ui) => ui.Engine.StrategicMapOrNull?.SeatedPlayer is not null;
}
