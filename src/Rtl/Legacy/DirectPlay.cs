namespace Aow.Rtl;

// The offline DirectPlay component (aowDPlayComp.pas). It lists the TCP/IP provider that
// DirectPlay lists on any current Windows, but it never connects and never joins a session, so
// the original's guards on Connected and InSession take their offline branch.
public class GDPlay(Component? owner = null) : Component(owner)
{

    // DPlay.pas: the TCP/IP service provider.
    public static Guid DPSPGUID_TCPIP { get; } = new("36E95EE0-8577-11CF-960C-0080C7534E82");

    public const int E_FAIL = unchecked((int)0x80004005);

    public Guid AppGUID { get; set; }
    public bool Connected => false;
    public bool InSession => false;
    public ConnectionType ConnectionType => ConnectionType.None;
    public object? DPlay => null;
    public int PlayerID => 0;
    public string SessionName { get; set; } = "";
    // SetPlayerName renames the session player only when connected and in a session.
    public string PlayerName { get; set; } = "";
    public string TCPPort { get; set; } = "";
    // The service providers found by GetConnections: their names and their TGDConnection items.
    public DelphiStringList Connections { get; } = [];
    public DelphiList<GDConnection> ConnectionItems { get; } = [];

    public void CheckMessages() { }

    // The original's EnumConnections callback adds the name and the item of each provider.
    public int GetConnections()
    {
        Connections.Clear();
        ConnectionItems.Clear();
        _ = Connections.Add("Internet TCP/IP Connection For DirectPlay");
        _ = ConnectionItems.Add(new GDConnection { FGuid = DPSPGUID_TCPIP, FType = ConnectionType.TCP });
        return 0;
    }

    // The offline component has no DirectPlay object to initialize the provider with.
    public int Connect(int index) => E_FAIL;
    // The original fails without a connection.
    public virtual int CreateSession() => E_FAIL;

    // The original sets its close flag only in a session.
    public void CloseSession() { }

    // The original sets its disconnect flag only when connected.
    public void DisConnect() { }
}

// aowDPlayComp.pas: a service provider found by EnumConnections.
public sealed class GDConnection
{
    public Guid FGuid { get; init; }
    public ConnectionType FType { get; init; }
}

public sealed class GDFile
{
}

public sealed class GDMessage
{
}
