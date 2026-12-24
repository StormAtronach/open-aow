// Translated from NetworkE.pas.
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Session;

namespace Aow.Game.Net;

// FEvents, FTokenManager, FPlayer, FActive. The token events of one player
public sealed class TokenControl : IDisposable
{
    // Only a construction test passes no manager, and its control is not asked for events or connections.
    private readonly TokenManager? _tokenManager;

    // NetworkE.pas:1189
    // { Keeps the events sorted on their token counters; an event without one goes to the end }
    public void Add(TokenEvent tokenEvent)
    {
        if (tokenEvent.TokenCounter != -1)
        {
            int index = 0;
            while (index != Events.Count && Events[index].TokenCounter < tokenEvent.TokenCounter)
            {
                index += 1;
            }

            if (index < Events.Count)
            {
                if (Events[index].TokenCounter == tokenEvent.TokenCounter)
                {
                    throw new InvalidOperationException("Double TokenCounter defined");
                }

                Events.Insert(index, tokenEvent);
            }
            else
            {
                Events.Add(tokenEvent);
            }
        }
        else
        {
            Events.Add(tokenEvent);
        }

        _tokenManager?.TokenExecutor.ReportAdded(tokenEvent, queue: TokenEventQueue.Player, player: Player);
    }

    // NetworkE.pas:1293
    // { A local player's events end with a TPassTokenTE (after a TSyncTE when the executer checks the
    //   sync); a remote player's events are prefetched only when they are complete }
    public bool PrefetchTokenEvents(TokenExecutor executor)
    {
        if (Global() || Local())
        {
            if (Events.Count != 0 || !executor.HoldTokenControl)
            {
                if (Local())
                {
                    if (executor.ChecksSync)
                    {
                        SyncTokenEvent syncEvent = RefCountedInitialization.Run(
                            () => new SyncTokenEvent(null),
                            initialize: built =>
                            {
                                built.Holder = _tokenManager!.Owner;
                                built.SyncValue = executor.GetSyncValue();
                            });
                        RefCountedInitialization.HandOffAndRelease(syncEvent, handOff: () => Events.Insert(0, tokenEvent: syncEvent));
                    }

                    TokenEvent tokenEvent = RefCountedInitialization.Run(
                        () => new PassTokenTokenEvent(null),
                        initialize: built => built.Holder = _tokenManager!.Owner);
                    RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () => Events.Add(tokenEvent));
                }

                for (int i = 0, last = Events.Count - 1; i <= last; i++)
                {
                    executor.PrefetchTokenEvent(Events[i]);
                }

                Events.Clear();
                return true;
            }
            else
            {
                return true;
            }
        }
        else
        {
            if (Remote())
            {
                int prefetchableCount = GetPrefetchableTokenEvents(executor);
                if (prefetchableCount > 0)
                {
                    for (int i = 0; i <= prefetchableCount - 1; i++)
                    {
                        executor.PrefetchTokenEvent(Events[i]);
                    }

                    for (int i = prefetchableCount - 1; i >= 0; i--)
                    {
                        Events.Delete(i);
                    }

                    return true;
                }
                else
                {
                    return false;
                }
            }
            else
            {
                return true;
            }
        }
    }

    // NetworkE.pas:1342
    // { A local player's prefetched events go to every other player }
    public void TokenEventsPrefetched(TokenExecutor executor, TokenEventList events)
    {
        if (Local() && !Global() && events.Count != 0)
        {
            _tokenManager!.TokenPackageDistributor.SendTokenEvents(PlayerIdExtensions.ToOriginal(Player), receiver: NetworkSession.AllPlayers, events);
        }
    }

    // NetworkE.pas:1169
    public TokenControl(TokenManager? manager, PlayerId? player)
    {
        // A construction test passes no manager.
        Events = new TokenEventList(null) { Holder = manager?.Owner };
        _tokenManager = manager;
        Player = player;
        Active = true;
        if (_tokenManager is not null && _tokenManager.TokenExecutor is not null)
        {
            _tokenManager.TokenExecutor.AddTokenControl(this);
        }
    }

    // NetworkE.pas:1211
    public void AddEvent(TokenEvent tokenEvent)
    {
        if (Remote())
        {
            throw new InvalidOperationException("Cannot Add Remote events");
        }

        Add(tokenEvent);
    }

    // NetworkE.pas:1218
    public void AddLocalEvent(TokenEvent tokenEvent) => Add(tokenEvent);

    // NetworkE.pas:1238
    public void AddEvents(TokenEventList events)
    {
        for (int i = 0, last = events.Count - 1; i <= last; i++)
        {
            AddEvent(events[i]);
        }
    }

    // NetworkE.pas:1180
    public void Dispose()
    {
        if (_tokenManager is not null && _tokenManager.TokenExecutor is not null)
        {
            _tokenManager.TokenExecutor.RemoveTokenControl(this);
        }

        Events.Dispose();
    }

    // NetworkE.pas:1223
    public void ClearEvents() => Events.Clear();

    // NetworkE.pas:1228
    public TokenEvent this[int index] => Events[index];

    // NetworkE.pas:1233
    public int GetCount() => Events.Count;

    // NetworkE.pas:1246
    public bool Local()
    {
        PlayerCommunicationControl playerCommunicationControl = _tokenManager!.TokenPackageDistributor.Pc.PlayerCommunicationControl;
        return playerCommunicationControl.GetPlayers(PlayerIdExtensions.ToOriginal(Player)).ConnectionMode == ConnectionMode.Local;
    }

    // NetworkE.pas:1252
    public bool Global()
    {
        PlayerCommunicationControl playerCommunicationControl = _tokenManager!.TokenPackageDistributor.Pc.PlayerCommunicationControl;
        return playerCommunicationControl.GetPlayers(PlayerIdExtensions.ToOriginal(Player)).ConnectionMode == ConnectionMode.Global;
    }

    // NetworkE.pas:1258
    public bool Remote()
    {
        PlayerCommunicationControl playerCommunicationControl = _tokenManager!.TokenPackageDistributor.Pc.PlayerCommunicationControl;
        return playerCommunicationControl.GetPlayers(PlayerIdExtensions.ToOriginal(Player)).ConnectionMode == ConnectionMode.Remote;
    }

    // NetworkE.pas:1266
    // { The number of events of a remote player that can be executed now: they must follow the
    //   executer's token counter without a gap, up to and including the first TPassTokenTE }
    public int GetPrefetchableTokenEvents(TokenExecutor executor)
    {
        if (Remote())
        {
            int prefetchableCount = 0;
            bool isInOrder = true;
            bool isPassToken = false;
            while (isInOrder && !isPassToken && prefetchableCount < Events.Count)
            {
                isInOrder = Events[prefetchableCount].TokenCounter == executor.TokenCounter + prefetchableCount;
                isPassToken = Events[prefetchableCount].EngineClass.ClassId == NetworkSession.ClassIdPassTokenTokenEvent;
                prefetchableCount += 1;
            }

            return isInOrder ? prefetchableCount : 0;
        }
        else
        {
            return Events.Count;
        }
    }

    public TokenEventList Events { get; }
    public PlayerId? Player { get; } = PlayerId.Independent;
    public bool Active { get; set; }
    public int Count => GetCount();

}
