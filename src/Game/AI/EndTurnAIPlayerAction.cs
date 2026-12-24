// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;

namespace Aow.Game.AI;

public class EndTurnAIPlayerAction(CustomNode? owner) : AIPlayerAction(owner), IAIPlayerActionClass
{

    // AI.pas:1032
    public override bool Process()
    {
        if (!Control.Player.SingleProcessCycle)
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            // The initialize step below sets it.
            TokenControl eventValueControl = null!;
            EndTurnTokenEvent tokenEvent = RefCountedInitialization.Run(
                () => new EndTurnTokenEvent(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.Player = Control.Player.PlayerIndex;
                    built.Day = strategicMap.Day;
                    built.Mode = EndTurnTokenEventMode.EndTurn;
                    eventValueControl = strategicMap.TokenManager.GetTokenControl(Control.Player.PlayerIndex);
                });
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () => eventValueControl.AddEvent(tokenEvent));
            return true;
        }
        else
        {
            return false;
        }
    }

    // AI.pas:1029
    public static new int Priority => 10;

}
