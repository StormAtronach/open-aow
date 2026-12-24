// Translated from NetworkE.pas.
using Aow.Engine.Nodes;

namespace Aow.Game.Net;

// FRefCount, FPlayerCommunicator, FPCSList. The base player communication control: one system,
// no transport
public class PlayerCommunicationControl : IDisposable
{
    internal int RefCount { get; private set; }

    // NetworkE.pas:549
    public virtual int LocalSystemId => 1;

    // NetworkE.pas:532
    public virtual int GetSystemCount() => 1;

    // NetworkE.pas:516
    public virtual bool Activate(PlayerCommunicator pc)
    {
        PlayerCommunicator = pc;
        return true;
    }

    // NetworkE.pas:498
    public virtual PlayerCommunicationSettings CreatePlayerCommunicationSettings() => new(null) { Holder = Creator.CreationHolder() };

    // NetworkE.pas:493
    public virtual string Name() => "";

    // NetworkE.pas:554
    public virtual bool ReceivePackageData(MemoryStream stream) => false;

    // NetworkE.pas:559
    public virtual bool SendPackageData(int playerNumber, MemoryStream stream) => false;

    // NetworkE.pas:468
    public PlayerCommunicationControl(EngineObject creator)
    {
        Creator = creator;
        RefCount = 1;
        try
        {
            PlayerCommunicationSettingsList = new PlayerCommunicationSettingsList(null) { Holder = Creator.CreationHolder() };
        }
        catch
        {
            try
            {
                Release();
            }
            catch (Exception releaseError)
            {
                _ = releaseError;
            }

            throw;
        }
    }

    // The node that created this control. It and the nodes it creates reach the engine through it.
    public EngineObject Creator { get; }

    // NetworkE.pas:475
    // A control whose constructor threw is released half built, so this test is live.
    public virtual void Dispose() => PlayerCommunicationSettingsList?.Dispose();

    // NetworkE.pas:481
    public void AddRef() => RefCount += 1;

    // NetworkE.pas:486
    public void Release()
    {
        RefCount -= 1;
        if (RefCount == 0)
        {
            Dispose();
        }
    }

    // NetworkE.pas:503
    // Every player of the map has settings. An index out of range still answers null, as in the original,
    // and a reader that asks for that reads FindPlayer.
    public PlayerCommunicationSettings GetPlayers(int index)
    {
        return (index >= 0 && index < PlayerCommunicationSettingsList.Count
            ? PlayerCommunicationSettingsList.Players[index]
            : null)!;
    }

    /// <summary>The settings of the player, or null when the index is out of range.</summary>
    public PlayerCommunicationSettings? FindPlayer(int index) => GetPlayers(index);

    // NetworkE.pas:511
    public int GetCount() => PlayerCommunicationSettingsList.Count;

    // NetworkE.pas:522
    public bool Setup(int count)
    {
        PlayerCommunicationSettingsList.Clear();
        for (int i = 0; i <= count - 1; i++)
        {
            CreatePlayerCommunicationSettings().Owner = PlayerCommunicationSettingsList;
        }

        return true;
    }

    // NetworkE.pas:537
    public int IndexOfSystemId(int systemId)
    {
        int result = GetCount();
        while (result != 0)
        {
            result -= 1;
            if (PlayerCommunicationSettingsList.Players[result].SystemId == systemId)
            {
                return result;
            }
        }

        return -1;
    }

    public int Count => GetCount();

    public sealed class PlayersAccessor(PlayerCommunicationControl target)
    {
        public PlayerCommunicationSettings this[int index] => target.GetPlayers(index);
    }

    public PlayersAccessor Players => new(this);
    // Activate sets it.
    public PlayerCommunicator PlayerCommunicator { get; private set; } = null!;
    public PlayerCommunicationSettingsList PlayerCommunicationSettingsList { get; }
}
