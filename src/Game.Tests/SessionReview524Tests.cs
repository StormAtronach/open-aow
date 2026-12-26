using Aow.Formats;
using Aow.Game.Commands;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.UI.Dialogs;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Issue 524 and deviations.md sections 106, 107, 108, 109, and 112.
[Collection("Engine")]
[EngineState]
public sealed class SessionReview524Tests
{
    private sealed class ValidationProbe(bool valid) : TokenEvent(null!)
    {
        public int Validations { get; private set; }

        public override bool Validate()
        {
            Validations++;
            return valid;
        }

        public override ExecuteResult Execute(TokenExecutor executor) => ExecuteResult.Done;
    }

    [InstalledManifestFact(playedSave: true)]
    public void LoadedPackHasNoSpellZero()
    {
        using InvariantFlowTests.InstalledSession session = new();
        Assert.NotEmpty(session.Engine.GamePack.SpellControl.RegisteredSpells);
        Assert.Null(session.Engine.GamePack.SpellControl.RegisteredSpells[0]);
    }

    [Fact]
    public void DuplicateEmptyPlayerNameGetsANumericSuffix()
    {
        SetupEvents events = new(new UIContext(EngineFixture.Engine));
        using SetupControl control = new(events) { Status = SetupStatuses.Remote };
        _ = new RemotePlayer(control.Settings.RemotePlayers) { Name = "" };

        Assert.Equal("2", control.ValidatePlayerName(""));
        _ = new RemotePlayer(control.Settings.RemotePlayers) { Name = "Bob" };
        Assert.Equal("Bob2", control.ValidatePlayerName("Bob"));
        _ = new RemotePlayer(control.Settings.RemotePlayers) { Name = "Ann8" };
        Assert.Equal("Ann9", control.ValidatePlayerName("Ann8"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MultiMoveCombinesEveryValidation(bool emulate)
    {
        using EmulatedOriginalBugs emulation = new(emulate);
        using MultiMoveTokenEvent multi = new(null) { Holder = EngineFixture.Engine };
        ValidationProbe first = new(valid: true) { Holder = EngineFixture.Engine };
        ValidationProbe second = new(valid: false) { Holder = EngineFixture.Engine };
        multi.Events.Add(first);
        multi.Events.Add(second);
        _ = first.Release();
        _ = second.Release();
        TokenExecutor executor = new TokenManager(EngineFixture.Engine).TokenExecutor;
        List<bool> reports = [];
        void Validated(object? sender, TokenEventValidatedEventArgs args) => reports.Add(args.IsValid);
        EngineFixture.Engine.Hooks.TokenEventValidated += Validated;
        try
        {
            Assert.Equal(ExecuteResult.Done, multi.Execute(executor));
        }
        finally
        {
            EngineFixture.Engine.Hooks.TokenEventValidated -= Validated;
        }

        Assert.Equal(emulate, actual: Assert.Single(reports));
        Assert.Equal(1, first.Validations);
        Assert.Equal(1, second.Validations);
    }

    [PbemSendHostTests.PbemTurnFact]
    public void RejectedPreviewMapIsDisposed()
    {
        string folder = NewFolder();
        string previousStartup = EngineFixture.Engine.StartupDirectory;
        try
        {
            string fileName = "reject.asg";
            File.Copy(PbemSendHostTests.PbemTurnFactAttribute.TurnFile, destFileName: Path.Combine(folder, fileName));
            EngineFixture.Engine.StartupDirectory = folder + Path.DirectorySeparatorChar;
            int disposals = 0;
            EngineFixture.Engine.FailPreviewRead = preview => preview.MapDestroying += (_, _) => disposals++;
            SetupEvents events = new(new UIContext(EngineFixture.Engine));
            using SetupControl control = new(events);

            Assert.False(control.PickMap(fileName));
            Assert.Equal(1, disposals);
        }
        finally
        {
            EngineFixture.Engine.FailPreviewRead = null;
            EngineFixture.Engine.StartupDirectory = previousStartup;
            Directory.Delete(folder, recursive: true);
        }
    }

    [PbemSendHostTests.PbemTurnFact]
    public void IncomingEmailChecksThePreviousMapsOwnPlayerCountAndDisposesBothMaps()
    {
        string folder = NewFolder();
        string emailIn = Path.Combine(folder, "EmailIn");
        _ = Directory.CreateDirectory(emailIn);
        string previousStartup = EngineFixture.Engine.StartupDirectory;
        string previousAddress = EngineFixture.Engine.Registry.GetLocalEmailAddress();
        try
        {
            string incomingPath = Path.Combine(folder, "incoming.asg");
            File.Copy(PbemSendHostTests.PbemTurnFactAttribute.TurnFile, destFileName: incomingPath);
            EngineFixture.Engine.StartupDirectory = folder + Path.DirectorySeparatorChar;
            string name;
            int day;
            int localId;
            int uniqueId;
            string address;
            using (StrategicMap initial = EngineFixture.Engine.CreatePreviewHsm<StrategicMap>(incomingPath, profile: GameProfile.WorldMap)
                ?? throw new InvalidOperationException("The PBEM fixture did not load."))
            {
                Player seat = initial.Players.GetPlayers(initial.CurrentPlayer);
                EmailGame game = seat.PbemSettings.EmailGame;
                name = game.Name;
                day = initial.Day;
                localId = 1;
                uniqueId = 12_345;
                address = game.EmailAddress;
            }

            string previousPath = Path.Combine(emailIn, name + ".asg");
            File.Copy(PbemSendHostTests.PbemTurnFactAttribute.TurnFile, destFileName: previousPath);
            EngineFixture.Engine.Registry.SetLocalEmailAddress(address);
            using EmailGameControl control = new(null) { Holder = EngineFixture.Engine };
            EmailGame local = control.CreateEmailGame(name, emailAddress: address);
            local.UniqueLocalId = localId;
            local.UniqueId = uniqueId;
            local.LastDay = day - 1;
            int previews = 0;
            int incomingDisposals = 0;
            int previousDisposals = 0;
            EngineFixture.Engine.FailPreviewRead = preview =>
            {
                previews++;
                if (previews == 1)
                {
                    preview.MapDestroying += (_, _) => incomingDisposals++;
                    StrategicMap incoming = (StrategicMap)preview;
                    EmailGame game = incoming.Players.GetPlayers(incoming.CurrentPlayer).PbemSettings.EmailGame;
                    game.UniqueLocalId = localId;
                    game.UniqueId = uniqueId;
                    return;
                }

                preview.MapDestroying += (_, _) => previousDisposals++;
                StrategicMap previous = (StrategicMap)preview;
                int oldCount = previous.Players.Count;
                previous.Players.SetNumberOfPlayers((byte)(previous.Players.NumberOfPlayers - 1));
                previous.SetCurrentPlayer(PlayerId.FromOriginal((sbyte)(oldCount - 1)));
            };

            string destination = control.ValidateIncomingGame(incomingPath, destination: "unchanged");

            Assert.EndsWith(name + "1.asg", destination, comparisonType: StringComparison.OrdinalIgnoreCase);
            Assert.Equal(2, previews);
            Assert.Equal(1, incomingDisposals);
            Assert.Equal(1, previousDisposals);
        }
        finally
        {
            EngineFixture.Engine.FailPreviewRead = null;
            EngineFixture.Engine.StartupDirectory = previousStartup;
            EngineFixture.Engine.Registry.SetLocalEmailAddress(previousAddress);
            Directory.Delete(folder, recursive: true);
        }
    }

    [PbemSendHostTests.PbemTurnFact]
    public void PreviousPreviewDisposeFailureStillReleasesTheIncomingPreview()
    {
        string folder = NewFolder();
        string emailIn = Path.Combine(folder, "EmailIn");
        _ = Directory.CreateDirectory(emailIn);
        string previousStartup = EngineFixture.Engine.StartupDirectory;
        string previousAddress = EngineFixture.Engine.Registry.GetLocalEmailAddress();
        try
        {
            string incomingPath = Path.Combine(folder, "incoming.asg");
            File.Copy(PbemSendHostTests.PbemTurnFactAttribute.TurnFile, destFileName: incomingPath);
            EngineFixture.Engine.StartupDirectory = folder + Path.DirectorySeparatorChar;
            string name;
            int day;
            string address;
            using (StrategicMap initial = EngineFixture.Engine.CreatePreviewHsm<StrategicMap>(incomingPath, profile: GameProfile.WorldMap)
                ?? throw new InvalidOperationException("The PBEM fixture did not load."))
            {
                Player seat = initial.Players.GetPlayers(initial.CurrentPlayer);
                EmailGame game = seat.PbemSettings.EmailGame;
                name = game.Name;
                day = initial.Day;
                address = game.EmailAddress;
            }

            const int localId = 1;
            const int uniqueId = 12_345;
            string previousPath = Path.Combine(emailIn, name + ".asg");
            File.Copy(PbemSendHostTests.PbemTurnFactAttribute.TurnFile, destFileName: previousPath);
            EngineFixture.Engine.Registry.SetLocalEmailAddress(address);
            using EmailGameControl control = new(null) { Holder = EngineFixture.Engine };
            EmailGame local = control.CreateEmailGame(name, emailAddress: address);
            local.UniqueLocalId = localId;
            local.UniqueId = uniqueId;
            local.LastDay = day - 1;
            int previews = 0;
            int incomingDisposals = 0;
            int previousDisposals = 0;
            EngineFixture.Engine.FailPreviewRead = preview =>
            {
                previews++;
                if (previews == 1)
                {
                    preview.MapDestroying += (_, _) => incomingDisposals++;
                    StrategicMap incoming = (StrategicMap)preview;
                    EmailGame game = incoming.Players.GetPlayers(incoming.CurrentPlayer).PbemSettings.EmailGame;
                    game.UniqueLocalId = localId;
                    game.UniqueId = uniqueId;
                    return;
                }

                void Fail(object? sender, EventArgs args)
                {
                    _ = sender;
                    _ = args;
                    preview.MapDestroying -= Fail;
                    previousDisposals++;
                    throw new InvalidOperationException("previous dispose failed");
                }

                preview.MapDestroying += Fail;
            };

            InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => control.ValidateIncomingGame(incomingPath, destination: "unchanged"));
            Assert.Equal("previous dispose failed", error.Message);
            Assert.Equal(2, previews);
            Assert.Equal(1, incomingDisposals);
            Assert.Equal(1, previousDisposals);
        }
        finally
        {
            EngineFixture.Engine.FailPreviewRead = null;
            EngineFixture.Engine.StartupDirectory = previousStartup;
            EngineFixture.Engine.Registry.SetLocalEmailAddress(previousAddress);
            Directory.Delete(folder, recursive: true);
        }
    }

    [PbemSendHostTests.PbemTurnFact]
    public void CampaignTransferFailureDisposesThePreview()
    {
        string folder = NewFolder();
        GameEngine engine = EngineFixture.Engine;
        WorldMapCampaign? previousCampaign = engine.Campaign;
        try
        {
            string fileName = Path.Combine(folder, "transfer.asg");
            File.Copy(PbemSendHostTests.PbemTurnFactAttribute.TurnFile, destFileName: fileName);
            typeof(GameEngine).GetProperty(nameof(GameEngine.Campaign))!.SetValue(engine, value: null);
            int disposals = 0;
            engine.FailPreviewRead = preview => preview.MapDestroying += (_, _) => disposals++;
            CampaignTransferSettings settings = new(null) { Holder = engine };

            _ = Assert.Throws<NullReferenceException>(() => settings.SetupSelection(fileName));
            Assert.Equal(1, disposals);
        }
        finally
        {
            engine.FailPreviewRead = null;
            typeof(GameEngine).GetProperty(nameof(GameEngine.Campaign))!.SetValue(engine, value: previousCampaign);
            Directory.Delete(folder, recursive: true);
        }
    }

    private static string NewFolder()
    {
        string folder = Path.Combine(EngineFixture.Root, $"k524-{Guid.NewGuid():N}");
        _ = Directory.CreateDirectory(folder);
        return folder;
    }
}
