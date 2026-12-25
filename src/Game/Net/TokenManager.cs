// Translated from NetworkE.pas.
using Aow.Game.Session;

namespace Aow.Game.Net;

// _tokenExecutor, _tokenPackageDistributor, _owner, _tokenControls (one per player, nil for a
// free slot), OnMessage
public sealed class TokenManager : IDisposable
{

    // NetworkE.pas:1606
    public TokenManager(GameEngine? owner)
    {
        Owner = owner;
        _tokenControls = [];
        TokenExecutor = CreateTokenExecutor();
        TokenPackageDistributor = CreateTokenPackageDistributor();
    }

    public TokenManager(GameEngine? owner, Action<object, string>? message) : this(owner) => _message = message;

    private readonly List<TokenControl?> _tokenControls;
    private readonly Action<object, string>? _message;

    // NetworkE.pas:1642
    public TokenExecutor CreateTokenExecutor() => new(this);

    // NetworkE.pas:1647
    public TokenPackageDistributor CreateTokenPackageDistributor() => new(this);

    // NetworkE.pas:1652
    public TokenControl CreateTokenControl(PlayerId? player) => new(this, player);

    // NetworkE.pas:1628
    public void Initialize(PlayerCommunicator communicator)
    {
        TokenPackageDistributor.SetPC(communicator);
        if (communicator.PlayerCommunicationControl.GetCount() > 0)
        {
            ClearPlayers();
            for (int playerNumber = 0, last = communicator.PlayerCommunicationControl.GetCount() - 1; playerNumber <= last; playerNumber++)
            {
                CreatePlayer(PlayerId.FromOriginal(playerNumber));
            }
        }

        TokenExecutor.Initialize(0);
    }

    // NetworkE.pas:1657
    public void Process() => TokenExecutor.Process();

    // NetworkE.pas:1694
    // { A player is ready when nothing of his waits: no system events, no token events, and his events
    //   are not being executed }
    public bool PlayerReady(PlayerId? player)
    {
        if (PlayerIdExtensions.ToOriginal(player) < _tokenControls.Count && _tokenControls[PlayerIdExtensions.ToOriginal(player)] is not null)
        {
            // The test above found the control.
            bool isBusy = TokenExecutor.SystemEvents.Count != 0 || _tokenControls[PlayerIdExtensions.ToOriginal(player)]!.GetCount() != 0;
            if (!isBusy)
            {
                TokenControl? tokenControl = _tokenControls[PlayerIdExtensions.ToOriginal(player)];
                isBusy = TokenExecutor.PrefetchTokenControl == tokenControl && TokenExecutor.State.Contains(TokenExecutorStates.Executing);
            }

            return !isBusy;
        }
        else
        {
            return false;
        }
    }

    // NetworkE.pas:1663
    public void CreatePlayer(PlayerId? player)
    {
        if (PlayerIdExtensions.ToOriginal(player) >= _tokenControls.Count || _tokenControls[PlayerIdExtensions.ToOriginal(player)] is null)
        {
            while (PlayerIdExtensions.ToOriginal(player) >= _tokenControls.Count)
            {
                _tokenControls.Add(null);
            }

            TokenControl createTokenControl = CreateTokenControl(player);
            _tokenControls[PlayerIdExtensions.ToOriginal(player)] = createTokenControl;
        }
    }

    // NetworkE.pas:1673
    public void DeletePlayer(PlayerId player)
    {
        if (player.Value < _tokenControls.Count && _tokenControls[player.Value] is not null)
        {
            IDisposable? tokenControl = _tokenControls[player.Value];
            _tokenControls[player.Value] = null;
            tokenControl?.Dispose();
        }
    }

    // NetworkE.pas:1682
    public void ClearPlayers()
    {
        while (_tokenControls.Count != 0)
        {
            if (_tokenControls[^1] is not null)
            {
                (_tokenControls[^1] as IDisposable)?.Dispose();
            }

            _tokenControls.RemoveAt(_tokenControls.Count - 1);
        }
    }

    // NetworkE.pas:1614
    public void Dispose()
    {
        ClearPlayers();
        _tokenControls.Clear();
        TokenExecutor.Dispose();
    }

    // NetworkE.pas:1623
    public int GetCount() => _tokenControls.Count;

    // NetworkE.pas:1710. The map creates a control for every player it has, so the readers read on. A
    // player without one still answers null, as the original does. A reader that asks whether the
    // control exists asks FindTokenControl.
    public TokenControl GetTokenControl(PlayerId? player) => (PlayerIdExtensions.ToOriginal(player) < _tokenControls.Count ? _tokenControls[PlayerIdExtensions.ToOriginal(player)] : null)!;

    /// <summary>The control of the player, or null when the player has none.</summary>
    public TokenControl? FindTokenControl(PlayerId? player) => GetTokenControl(player);

    // NetworkE.pas:1718
    public void ReportMessage(string message) => _message?.Invoke(this, message);

    public TokenExecutor TokenExecutor { get; }
    public TokenPackageDistributor TokenPackageDistributor { get; }
    public GameEngine? Owner { get; }
    public int Count => GetCount();

    public sealed class TokenControlsAccessor(TokenManager target)
    {
        public TokenControl this[PlayerId? player] => target.GetTokenControl(player);
    }

    public TokenControlsAccessor TokenControls => new(this);
}
