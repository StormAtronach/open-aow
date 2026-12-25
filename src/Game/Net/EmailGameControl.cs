// Translated from AoWE.pas.
using System.Globalization;
using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Game.Draw;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Rtl;
using static Aow.Rtl.DelphiRandom;
using static Aow.Rtl.DelphiStreams;
using static Aow.Rtl.DelphiStrings;
using static Aow.Rtl.DelphiTextCompare;

namespace Aow.Game.Net;

// Why an attachment is not taken this poll. None means the destination is set. File means the
// bytes were read completely and are not a turn this game takes for a reason in the file. Game
// means the same bytes pass when the local address or the stored games change. Unstable means
// the read did not finish, and the next poll tries again.
internal enum IncomingRejection
{
    None,
    File,
    Game,
    Unstable,
}

// The destination ValidateIncomingGame already returned, with the reason it is empty.
internal readonly record struct IncomingMail(string Destination, IncomingRejection Rejection);

// games
public sealed class EmailGameControl : EngineObject
{
    // Diplomacy.pas:2489
    public EmailGameControl(CustomNode? owner) : base(owner) => _games = new EmailGameList(null) { Holder = CreationHolder() };

    private readonly EmailGameList _games;

    // Diplomacy.pas:2495
    public override void Dispose()
    {
        _games.Dispose();
        base.Dispose();
    }

    // Diplomacy.pas:2498
    public int CreateUniqueLocalId()
    {
        int result = 1;
        while (_games.IndexOfUniqueLocalId(result) != -1)
        {
            result += 1;
        }

        return result;
    }

    // Diplomacy.pas:2504
    public void Load()
    {
        _games.Clear();
        string fileName = $"{GetEngine().StartupDirectory}EmailIn\\egames.pfs";
        if (RtlHost.Files.FileExists(fileName))
        {
            if (GetFileCrc32(fileName) == GetEngine().Registry.GetEmailGamesCrc())
            {
                GetEngine().ReadFromFile(fileName, _games, progress: null);
            }
        }
    }

    // Diplomacy.pas:2514
    public void Save()
    {
        try
        {
            string fileName = $"{GetEngine().StartupDirectory}EmailIn\\egames.pfs";
            if (!GetEngine().WriteToFile($"{GetEngine().StartupDirectory}EmailIn\\egames.pfs", _games, progress: null))
            {
                return;
            }

            int fileCrc = GetFileCrc32(fileName);
            GetEngine().Registry.SetEmailGamesCrc(fileCrc);
        }
        catch (Exception error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
        }
    }

    // Diplomacy.pas:2525
    public EmailGame? FindEmailGame(EmailGame game)
    {
        int index = _games.IndexOfUniqueLocalId(game.UniqueLocalId);
        return index != -1 && game.UniqueId != 0 && _games.GetEmailGames(index).UniqueId == game.UniqueId
            ? _games.GetEmailGames(index)
            : null;
    }

    // Diplomacy.pas:2535
    public bool EmailGameRestarted(EmailGame game)
    {
        if (game.SecurityId != 0)
        {
            EmailGame? localGame = FindEmailGame(game);
            return localGame is null || game.SecurityId != localGame.SecurityId;
        }
        else
        {
            return false;
        }
    }

    // Diplomacy.pas:2546
    public int GenerateSecurityId() => Random(PixelFormats.ElapsedMilliseconds & 0xFF_FF_FF) + 1;

    // Diplomacy.pas:2549
    public bool UpdateGame(EmailGame game)
    {
        EmailGame? localGame = FindEmailGame(game);
        if (localGame is not null)
        {
            localGame.LastDay = game.LastDay;
            localGame.SecurityId = GenerateSecurityId();
            game.SecurityId = localGame.SecurityId;
            Save();
            return true;
        }
        else
        {
            return false;
        }
    }

    // Diplomacy.pas:2564
    public EmailGame CreateEmailGame(string name, string emailAddress)
    {
        EmailGame result = new(null)
        {
            Holder = CreationHolder(),
            EmailAddress = emailAddress,
            UniqueLocalId = CreateUniqueLocalId(),
            UniqueId = Random(PixelFormats.ElapsedMilliseconds & 0xFF_FF_FF) + 1,
            SecurityId = GenerateSecurityId(),
            Name = name
        };
        result.SetOwner(_games);
        Save();
        return result;
    }

    // Diplomacy.pas:2576
    public string ValidateIncomingGame(string fileName, string destination)
        => ValidateIncomingGame(fileName, destination: destination, onFailure: null).Destination;

    internal IncomingMail ValidateIncomingGame(string fileName, string destination, Action<Exception>? onFailure)
        => ValidateIncoming(destination, onFailure: onFailure, loadIncoming: () => GetEngine().CreatePreviewHsm<StrategicMap>(fileName, profile: GameProfile.WorldMap));

    // The bytes were already read. The preview does not open fileName.
    internal IncomingMail ValidateIncomingGame(byte[] bytes, string fileName, string destination, Action<Exception>? onFailure)
        => ValidateIncoming(destination, onFailure: onFailure, loadIncoming: () => GetEngine().CreatePreviewHsm<StrategicMap>(bytes, fileName: fileName, profile: GameProfile.WorldMap));

    private IncomingMail ValidateIncoming(string destination, Action<Exception>? onFailure, Func<StrategicMap?> loadIncoming)
    {
        StrategicMap? incomingMap = null;
        StrategicMap? previousMap = null;
        IncomingRejection rejection = IncomingRejection.File;
        // { Addressability survives elimination of this assignment. }
        try
        {
            destination = "";
            incomingMap = loadIncoming();
            bool isCurrentPlayerValid = incomingMap is not null && incomingMap.ConnectionType == PlayerConnectionType.Email && PlayerIdExtensions.ToOriginal(incomingMap.CurrentPlayer) > 0;
            if (isCurrentPlayerValid)
            {
                // The test above found the map.
                int count = incomingMap!.Players.Count;
                isCurrentPlayerValid = PlayerIdExtensions.ToOriginal(incomingMap.CurrentPlayer) < count;
            }

            // A valid current player comes from a map that was read.
            if (isCurrentPlayerValid && incomingMap!.Players.GetPlayers(incomingMap.CurrentPlayer).PbemSettings.Status.Contains(PbemPlayerStatuses.NewTurn))
            {
                if (CompareText(b: GetEngine().Registry.GetLocalEmailAddress(), a: incomingMap.Players.GetPlayers(incomingMap.CurrentPlayer).PbemSettings.EmailGame.EmailAddress) == 0)
                {
                    EmailGame? localGame = FindEmailGame(incomingMap.Players.GetPlayers(incomingMap.CurrentPlayer).PbemSettings.EmailGame);
                    string name = "";
                    bool canOverwrite = false;
                    if (localGame is not null)
                    {
                        if (incomingMap.Day > localGame.LastDay)
                        {
                            name = incomingMap.Players.GetPlayers(incomingMap.CurrentPlayer).PbemSettings.EmailGame.Name;
                            if (RtlHost.Files.FileExists($"{GetEngine().StartupDirectory}EmailIn\\{name}.asg"))
                            {
                                previousMap = GetEngine().CreatePreviewHsm<StrategicMap>($"{GetEngine().StartupDirectory}EmailIn\\{name}.asg", profile: GameProfile.WorldMap);
                                if (previousMap is not null)
                                {
                                    // The previous map has its own player count (deviations.md section 100).
                                    bool isPreviousPlayerValid = PlayerIdExtensions.ToOriginal(previousMap.CurrentPlayer) > 0;
                                    if (isPreviousPlayerValid)
                                    {
                                        int count = previousMap.Players.Count;
                                        isPreviousPlayerValid = PlayerIdExtensions.ToOriginal(previousMap.CurrentPlayer) < count;
                                    }

                                    if (isPreviousPlayerValid)
                                    {
                                        Player? previousPlayer = previousMap.Players.GetPlayers(previousMap.CurrentPlayer);
                                        Player? incomingPlayer = incomingMap.Players.GetPlayers(incomingMap.CurrentPlayer);
                                        bool isSameGame = previousPlayer.PbemSettings.EmailGame.UniqueLocalId == incomingPlayer.PbemSettings.EmailGame.UniqueLocalId;
                                        if (isSameGame)
                                        {
                                            Player? previousPlayerForId = previousMap.Players.GetPlayers(previousMap.CurrentPlayer);
                                            Player? incomingPlayerForId = incomingMap.Players.GetPlayers(incomingMap.CurrentPlayer);
                                            isSameGame = previousPlayerForId.PbemSettings.EmailGame.UniqueId == incomingPlayerForId.PbemSettings.EmailGame.UniqueId;
                                        }

                                        if (isSameGame)
                                        {
                                            canOverwrite = true;
                                        }
                                    }
                                }
                            }
                        }
                        else
                        {
                            // The day is not past the day already stored for this game.
                            rejection = IncomingRejection.Game;
                        }
                    }
                    else
                    {
                        name = incomingMap.Players.GetPlayers(incomingMap.CurrentPlayer).PbemSettings.EmailGame.Name;
                    }

                    if (!IsEmpty(name))
                    {
                        int fileNumber = 0;
                        destination = $"{GetEngine().StartupDirectory}EmailIn\\{name}.asg";
                        while (!canOverwrite && RtlHost.Files.FileExists(destination))
                        {
                            fileNumber += 1;
                            destination = $"{GetEngine().StartupDirectory}EmailIn\\{name}{fileNumber.ToString(CultureInfo.InvariantCulture)}.asg";
                        }

                        rejection = IncomingRejection.None;
                    }
                }
                else
                {
                    // The turn is addressed to someone else.
                    rejection = IncomingRejection.Game;
                }
            }
        }
        catch (Exception error)
        {
            rejection = IncomingRejection.Unstable;
            if (onFailure is not null)
            {
                onFailure(error);
            }
            else
            {
                HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            }
        }
        finally
        {
            try
            {
                previousMap?.Dispose();
            }
            finally
            {
                // A previous-map teardown failure still releases the incoming map (deviations.md section 112).
                incomingMap?.Dispose();
            }
        }
        return new IncomingMail(Destination: destination, Rejection: rejection);
    }

    // The local address and every stored e-mail game. Check E-mail reads a rejected turn of
    // another game, or a turn that is not due yet, again when this text changes.
    internal string IncomingDecisionKey()
    {
        string address = GetEngine().Registry.GetLocalEmailAddress();
        List<string> parts = [Field(address)];
        for (int i = 0; i < _games.Count; i++)
        {
            EmailGame game = _games.GetEmailGames(i);
            parts.Add(string.Join(
                separator: "|",
                values:
                [
                    game.UniqueLocalId.ToString(CultureInfo.InvariantCulture),
                    game.UniqueId.ToString(CultureInfo.InvariantCulture),
                    game.LastDay.ToString(CultureInfo.InvariantCulture),
                    game.SecurityId.ToString(CultureInfo.InvariantCulture),
                    Field(game.Name),
                    Field(game.EmailAddress),
                ]));
        }

        return string.Join(separator: "\n", values: parts);

        static string Field(string text) => text.Length.ToString(CultureInfo.InvariantCulture) + ":" + text;
    }

    private static int GetFileCrc32(string fileName)
    {
        MemoryStream contents = new();
        try
        {
            Stream fileStream = OpenFile(fileName, mode: FileOpenMode.Read);
            try
            {
                StreamExtensions.LoadFromStream(contents, source: fileStream);
                return EngineServices.GetCrc32(size: (int)contents.Length, buffer: (ReadOnlySpan<byte>)contents.GetBuffer());
            }
            finally
            {
                fileStream.Dispose();
            }
        }
        finally
        {
            contents.Dispose();
        }
    }
}
