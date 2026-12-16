#nullable disable warnings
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
            TokenControl eventValueControl = null;
            EndTurnTokenEvent eventValue = RefCountedInitialization.Run(
                () => new EndTurnTokenEvent(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.Player = Control.Player.PlayerIndex;
                    built.Day = strategicMap.Day;
                    built.Mode = EndTurnTokenEventMode.EndTurn;
                    eventValueControl = strategicMap.TokenManager.GetTokenControl(Control.Player.PlayerIndex);
                });
            RefCountedInitialization.HandOffAndRelease(eventValue, handOff: () => eventValueControl.AddEvent(eventValue));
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
