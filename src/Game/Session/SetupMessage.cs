// The setup package codes of AoWSetup.pas (#349). They stay numbers on the wire, in SetupPackage.MessageId.
namespace Aow.Game.Session;

/// <summary>The message a setup package carries between the host and the clients of a network game.</summary>
public enum SetupMessage
{
    /// <summary>Client to host: a remote player joins (the RemotePlayer in Data).</summary>
    ConnectPlayer = 1,

    /// <summary>Client to host: a remote player leaves (its remote id in Param2).</summary>
    DisconnectPlayer = 2,

    /// <summary>Client to host: the remote player's changed settings (the RemotePlayer in Data).</summary>
    UpdatePlayer = 3,

    /// <summary>Host to clients: the game settings in Data, read in the player setup phase.</summary>
    Settings = 4,

    /// <summary>Host to clients: the game settings in Data, then load the map.</summary>
    LoadMap = 5,

    /// <summary>Host to clients: the final game settings in Data, then set up the game.</summary>
    SetupMap = 6,

    /// <summary>Client to host: the player in Param2 finished loading the map.</summary>
    MapLoaded = 7,

    /// <summary>Client to host: the customized leader in Data, for the player in Param2.</summary>
    LeaderCustomized = 8,

    /// <summary>Host to a client: the client's version does not match the host's (major in Param2, minor in Param1).</summary>
    IncompatibleVersion = 9,

    /// <summary>Host to clients: the host starts sending the map.</summary>
    SendingMaps = 10,

    /// <summary>Client to host: the client received the map (the RemotePlayer in Data).</summary>
    MapReceived = 11,
}

public static class SetupMessageConversions
{
    extension(SetupMessage)
    {
        /// <summary>Maps a wire code from <see cref="SetupPackage.MessageId"/> to its enum member, or null when unknown.</summary>
        public static SetupMessage? FromWire(int messageId) => messageId switch
        {
            (int)SetupMessage.ConnectPlayer => SetupMessage.ConnectPlayer,
            (int)SetupMessage.DisconnectPlayer => SetupMessage.DisconnectPlayer,
            (int)SetupMessage.UpdatePlayer => SetupMessage.UpdatePlayer,
            (int)SetupMessage.Settings => SetupMessage.Settings,
            (int)SetupMessage.LoadMap => SetupMessage.LoadMap,
            (int)SetupMessage.SetupMap => SetupMessage.SetupMap,
            (int)SetupMessage.MapLoaded => SetupMessage.MapLoaded,
            (int)SetupMessage.LeaderCustomized => SetupMessage.LeaderCustomized,
            (int)SetupMessage.IncompatibleVersion => SetupMessage.IncompatibleVersion,
            (int)SetupMessage.SendingMaps => SetupMessage.SendingMaps,
            (int)SetupMessage.MapReceived => SetupMessage.MapReceived,
            _ => null,
        };
    }
}
