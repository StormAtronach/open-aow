// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Combat;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;

namespace Aow.Game.Commands;

public class TerminatePlayerTokenEvent(CustomNode? owner) : TokenEvent(owner)
{
    public new const int ClassId = 131_836;

    public PlayerId? Player { get; set; } = PlayerId.Independent;

    public ExitGameCallBack? ExitCallback { get; set; }
    public ExitGameMode ExitMode { get; set; }

    internal override bool EndsTurn => true;

    // MoveT.PAS:3249
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        Player = persister.OptionalPlayer(name: "Player", value: Player, width: IdWidth.UnsignedByte, fallback: 0);
    }

    // MoveT.PAS:3255
    public override ExecuteResult Execute(TokenExecutor executor)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        strategicMap.Players.GetPlayers(Player).PlayerType = PlayerType.Cpu3;
        // Only a player who leaves a network game sends this event, and such a game has the control.
        RemotePlayerCommunicationControl remotePlayerCommunicationControl = (RemotePlayerCommunicationControl)strategicMap.PlayerCommunicator.PlayerCommunicationControl!;
        remotePlayerCommunicationControl.SetConnectionMode(PlayerIdExtensions.ToOriginal(Player), mode: ConnectionMode.Global);
        remotePlayerCommunicationControl.SetSystemId(PlayerIdExtensions.ToOriginal(Player), systemId: 0);
        strategicMap.CancelCombatRequestOf(Player);

        if (!strategicMap.Players.GetPlayers(Player).SingleProcessCycle)
        {
            strategicMap.PlayerControl.EndTurn(Player);
        }

        StrategicMap engineStrategicMap = GetEngine().StrategicMap;
        engineStrategicMap.Players.Update();
        if (engineStrategicMap.SeatedPlayer != Player)
        {
            MessageEventLog log = RefCountedInitialization.Run(
                () => new MessageEventLog(null, holder: CreationHolder()),
                initialize: built =>
                {
                    built.Buttons = MessageEventLogButtons.Ok;
                    built.Layout = MessageEventLogLayout.Normal;
                    string name = GetEngine().StrategicMap.Players.GetPlayers(Player).GetName();
                    string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_leftGameFormat), arguments: [name]);
                    _ = built.Message.Add(format);
                    // { Append the departure message, as in the original. }
                });
            RefCountedInitialization.HandOffAndRelease(log, handOff: () => GetEngine().StrategicMap.TriggerExecuteEventLog(log, immediate: false, done: null));
        }
        else
        {
            GetEngine().StrategicMap.ExecuteExitGame();
            ExitCallback?.Invoke(ExitMode, Exited: true);
        }

        return ExecuteResult.Done;
    }

    private static readonly string s_leftGameFormat = "%s left the game!";
}
