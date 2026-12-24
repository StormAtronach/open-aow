// Translated from NetworkE.pas.

using System.Diagnostics.CodeAnalysis;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Session;

namespace Aow.Game.Net;

// FTokenManager, FPC. Sends the token events of the local players in token packages and files
// the received ones with their players' token controls
public sealed class TokenPackageDistributor(TokenManager? manager)
{
    // A construction test passes no manager.
    internal TokenManager? TokenManager { get; } = manager;

    // The map sets it when it initializes the token manager. Before that it is null, and a reader that asks
    // for that state reads the nullable twin.
    [AllowNull]
    internal PlayerCommunicator Pc { get => field!; private set; }
    internal PlayerCommunicator? PcOrNull => Pc;

    // NetworkE.pas:1136
    // { The token events of a package from another system go to the token control of the sending player,
    //   unless they were already executed or are already there. }
    public void TokenPackageReceived(TokenPackage package)
    {
        if (TokenManager is not null)
        {
            if (Pc.PlayerCommunicationControl.LocalSystemId != Pc.PlayerCommunicationControl.GetPlayers(package.Sender).SystemId)
            {
                for (int i = 0, last = package.TokenEvents.Count - 1; i <= last; i++)
                {
                    if (package.TokenEvents[i].TokenCounter >= TokenManager.TokenExecutor.TokenCounter)
                    {
                        TokenEvent tokenEvent = package.TokenEvents[i];
                        if (TokenManager.GetTokenControl(PlayerId.FromOriginal(package.Sender)).Events.IndexOfTokenCounter(tokenEvent.TokenCounter) == -1)
                        {
                            TokenEvent tokenEventForAdd = package.TokenEvents[i];
                            TokenManager.GetTokenControl(PlayerId.FromOriginal(package.Sender)).Add(tokenEventForAdd);
                            TokenManager.GetTokenControl(PlayerId.FromOriginal(package.Sender)).Events.SortOnTokenCounter();
                        }
                        else
                        {
                            TokenManager.ReportMessage("TokenEvent already exists");
                        }
                    }
                    else
                    {
                        TokenManager.ReportMessage("TokenEvent already executed");
                    }
                }
            }
        }
    }

    // NetworkE.pas:1157
    public void SendTokenEvents(int playerNumber, int receiver, TokenEventList events)
    {
        TokenPackage package = RefCountedInitialization.Run(
            () => new TokenPackage(null),
            initialize: built => built.Holder = Pc);
        RefCountedInitialization.HandOffAndRelease(package, handOff: () =>
        {
            package.TokenEvents.Assign(events, engine: null);
            _ = Pc.SendDataPackage(package, sender: PlayerId.FromOriginal(playerNumber), receiver);
        });
    }

    // NetworkE.pas:1119
    public void SetPC(PlayerCommunicator communicator)
    {
        PcOrNull?.Received -= DataPackageReceived;

        Pc = communicator;
        PcOrNull?.Received += DataPackageReceived;
    }

    // NetworkE.pas:1128
    public void DataPackageReceived(object? sender, EventArgs e)
    {
        if (((PlayerCommunicator)sender!).ReceivedPackage is TokenPackage package)
        {
            TokenPackageReceived(package);
        }
    }

    public PlayerCommunicator PC => Pc;
}
