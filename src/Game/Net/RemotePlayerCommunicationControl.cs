#nullable disable warnings
// Translated from NetworkE.pas.
using Aow.Engine.Nodes;

using static Aow.Rtl.DelphiMemory;

namespace Aow.Game.Net;

// FLocalSystemID, FPackageDataList, FOnSendData. The control of a network game: the transport
// sends through the setup transport and hands what arrives to DataReceived
public sealed class RemotePlayerCommunicationControl(EngineObject? creator, Func<ReadOnlyMemory<byte>, int, bool> sendData) : PlayerCommunicationControl(creator)
{

    private int _localSystemId;

    internal PackageDataList PackageDataList { get; } = new PackageDataList();

    private readonly Func<ReadOnlyMemory<byte>, int, bool> _sendData = sendData ?? throw new ArgumentNullException(nameof(sendData));

    // NetworkE.pas:819
    public override int LocalSystemId => _localSystemId;

    // NetworkE.pas:782
    // { The number of different system IDs among the players }
    public override int GetSystemCount()
    {
        int result = 0;
        for (int index = 0, last = PlayerCommunicationSettingsList.Count - 1; index <= last; index++)
        {
            int systemId = PlayerCommunicationSettingsList.Players[index].SystemId;
            bool isUnique = true;
            int otherIndex = 0;
            while (otherIndex != index && isUnique)
            {
                isUnique = systemId != PlayerCommunicationSettingsList.Players[otherIndex].SystemId;
                otherIndex += 1;
            }

            if (isUnique)
            {
                result += 1;
            }
        }

        return result;
    }

    // NetworkE.pas:776
    public override string Name() => "Remote";

    // NetworkE.pas:824
    public override bool ReceivePackageData(MemoryStream stream)
    {
        if (PackageDataList.Count != 0)
        {
            stream.SetLength(PackageDataList.PackageData[0].Length);
            int byteCount = (int)stream.Length;
            Move(PackageDataList.PackageData[0].GetBuffer().AsSpan(0, length: byteCount), destination: stream.GetBuffer().AsSpan(0, length: byteCount), count: byteCount);
            PackageDataList.Delete(0);
            return true;
        }
        else
        {
            return false;
        }
    }

    // NetworkE.pas:852
    // { A package for every player (AllPlayers) goes to system 0, the transport's broadcast; a package
    //   for every player or for a player on this system is also received here. }
    public override bool SendPackageData(int playerNumber, MemoryStream stream)
    {
        int systemId = playerNumber == NetworkSession.AllPlayers ? 0 : PlayerCommunicationSettingsList.Players[playerNumber].SystemId;

        bool result = systemId == _localSystemId || SendData(byteCount: (int)stream.Length, buffer: stream.GetBuffer(), systemId: systemId);

        if (playerNumber == NetworkSession.AllPlayers || systemId == _localSystemId)
        {
            PackageDataList.Add(stream);
        }

        return result;
    }

    // NetworkE.pas:765
    public override void Dispose()
    {
        PackageDataList?.Dispose();
        base.Dispose();
    }

    // NetworkE.pas:771
    public void Clear() => PackageDataList.Clear();

    // NetworkE.pas:803
    public void SetConnectionMode(int index, ConnectionMode mode) => PlayerCommunicationSettingsList.Players[index].ConnectionMode = mode;

    // NetworkE.pas:808
    public void SetSystemId(int index, int systemId) => PlayerCommunicationSettingsList.Players[index].SystemId = systemId;

    // NetworkE.pas:813
    public void Setup(int count, int localSystemId)
    {
        _ = Setup(count);
        _localSystemId = localSystemId;
    }

    // NetworkE.pas:837
    public void DataReceived(object buffer, int size, int systemId) => PackageDataList.AddData(buffer, byteCount: size);

    // NetworkE.pas:842
    public bool SendData(object buffer, int byteCount, int systemId) => _sendData(new ReadOnlyMemory<byte>((byte[])buffer, start: 0, length: byteCount), systemId);

}
