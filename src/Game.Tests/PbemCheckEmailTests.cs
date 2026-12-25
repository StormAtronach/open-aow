using System.Globalization;
using Aow.Formats;
using Aow.Game.Net;
using Aow.Game.Saves;
using Aow.Game.Session;
using Aow.Game.UI.Dialogs;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 577: Check E-mail moves real turn files (TPOP3Dlg.CheckAttachments, AoWPOP3Dlg.pas:87).
/// Each case runs the installed game in an unattended session with the shape of the desktop
/// host: the install reads, and the user directory is a temporary folder. The play-by-email start
/// in testdata/saves lies in the attachment folder under the user directory. A move happens whole or not
/// at all: a file the game cannot open for writing, or cannot delete, stays where it is, and
/// EmailIn and the list stay as they were at every later check.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class PbemCheckEmailTests
{
    private const string AttachmentName = "received-turn.asg";

    private const string StagingSuffix = ".openaow-incoming";

    // The text of Pop3Dialog.KeptTurnFileFormat, written out so this test also builds before that
    // message exists.
    private const string KeptTurnFileFormat = "Check E-mail did not finish moving the turn file. The copy is still at {0}.";

    // The setting text the documentation gives (platform.md section 9), and the host path of the
    // same folder.
    [PbemSendHostTests.PbemTurnFact]
    public void ATurnFileOfTheLocalPlayerSetAsDocumentedMovesToEmailIn() => AssertMoved(setting: static _ => "Attachments");

    [PbemSendHostTests.PbemTurnFact]
    public void ATurnFileOfTheLocalPlayerInAFolderGivenByItsHostPathMovesToEmailIn() => AssertMoved(setting: static user => Path.Combine(user, "Attachments"));

    // The local address belongs to no seat of the game, so the file is no turn of the local player.
    [PbemSendHostTests.PbemTurnFact]
    public void ATurnFileOfAnotherPlayerStays()
    {
        using CheckEmail check = new(localAddress: "nobody@example.invalid");
        AssertStaysTwice(check);
    }

    // A file the game cannot open for writing stays where it is, and a second check does not copy
    // it. Windows uses the read-only attribute. Linux and macOS use a read-only file mode. A
    // privileged process skips, because it ignores file modes.
    [ReadOnlyTurnFileFact]
    public void AReadOnlyTurnFileStaysAndIsNotCopiedTwice()
    {
        using CheckEmail check = new(localAddress: null);
        string file = check.Attachment;
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(file, fileAttributes: File.GetAttributes(file) | FileAttributes.ReadOnly);
        }
        else
        {
            File.SetUnixFileMode(file, mode: UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        }

        try
        {
            Assert.False(CanOpenForWriting(file), userMessage: "The read-only file did not refuse a write.");
            AssertStaysTwice(check);
        }
        finally
        {
            if (OperatingSystem.IsWindows())
            {
                File.SetAttributes(file, fileAttributes: File.GetAttributes(file) & ~FileAttributes.ReadOnly);
            }
            else
            {
                File.SetUnixFileMode(file, mode: UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
            }
        }
    }

    // The file service refuses the write open. The file stays, and a second check does not copy it.
    [PbemSendHostTests.PbemTurnFact]
    public void ATurnFileTheFileServiceCannotOpenForWritingStaysAndIsNotCopiedTwice()
    {
        using CheckEmail check = new(localAddress: null);
        RtlHost.Files = new RefusingFiles(RtlHost.Files, name: AttachmentName, refusesWriteOpen: true, refusesDelete: false);
        AssertStaysTwice(check);
    }

    // Polling CheckAttachments while an attachment stays unreadable logs the fallback warning once
    // per dialog opening, and again after ResetSearch.
    [PbemSendHostTests.PbemTurnFact]
    public void AReadOnlyAttachmentLogsItsFallbackOnceUntilResetSearch()
    {
        using CheckEmail check = new(localAddress: null);
        WarningLogger logger = new();
        using (logger.Isolate())
        {
            RtlHost.Files = new RefusingFiles(RtlHost.Files, name: AttachmentName, refusesWriteOpen: true, refusesDelete: false);

            Assert.Equal(0, check.Dialog.CheckAttachments());
            Assert.Equal(0, check.Dialog.CheckAttachments());
            Assert.Equal(0, check.Dialog.CheckAttachments());

            Assert.Equal(1, logger.Texts.Count(static text => text.Contains("ReadAttachment", comparisonType: StringComparison.Ordinal)));
            Assert.True(File.Exists(check.Attachment));

            check.Dialog.ResetSearch();
            Assert.Equal(0, check.Dialog.CheckAttachments());

            Assert.Equal(2, logger.Texts.Count(static text => text.Contains("ReadAttachment", comparisonType: StringComparison.Ordinal)));
        }
    }

    // On Linux and macOS a folder without write permission refuses the delete of a turn file the
    // game can open for writing. The file stays, and a second check does not copy it. There is no
    // file-service fallback.
    [UnixReadOnlyFolderFact]
    public void OnLinuxAndMacOSATurnFileInAReadOnlyFolderStaysAndIsNotCopiedTwice()
    {
        using CheckEmail check = new(localAddress: null);
        string folder = Path.GetDirectoryName(check.Attachment)!;
        SetDirectoryMode(folder, writable: false);
        try
        {
            Assert.False(CanCreateIn(folder), userMessage: "The read-only folder did not refuse creation.");
            AssertStaysTwice(check);
        }
        finally
        {
            SetDirectoryMode(folder, writable: true);
        }
    }

    // The file service refuses the delete. The file stays, and a second check does not copy it.
    [PbemSendHostTests.PbemTurnFact]
    public void ATurnFileWhoseDeleteTheFileServiceRefusesStaysAndIsNotCopiedTwice()
    {
        using CheckEmail check = new(localAddress: null);
        RtlHost.Files = new RefusingFiles(RtlHost.Files, name: AttachmentName, refusesWriteOpen: false, refusesDelete: true);
        AssertStaysTwice(check);
    }

    // Windows keeps the read-only attribute, which refuses a write. On Linux and macOS a
    // privileged process has effective user id 0 and ignores file modes, so this fact skips there.
    private sealed class ReadOnlyTurnFileFactAttribute : FactAttribute
    {
        public ReadOnlyTurnFileFactAttribute()
        {
            if (!OperatingSystem.IsWindows() && Environment.IsPrivilegedProcess)
            {
                Skip = "A privileged process ignores file modes, so a read-only file does not refuse a write.";
            }
            else if (ConfiguredPaths.ConfiguredFullGameRoot is null)
            {
                Skip = ConfiguredPaths.MissingGameRootEnvironmentMessage;
            }
            else if (TestData.MissingSaveMessage(TestData.PbemStartName) is { } missing)
            {
                Skip = missing;
            }
        }
    }

    // A refused delete stages the attachment once for the dialog opening. Three polls write the
    // staged copy once, and ResetSearch plus a fourth poll write it a second time. The test runs
    // on every platform through the refusing file service.
    [PbemSendHostTests.PbemTurnFact]
    public void ARefusedDeleteStagesTheAttachmentOnceUntilResetSearch()
    {
        using CheckEmail check = new(localAddress: null);
        CountingFiles files = new(new RefusingFiles(RtlHost.Files, name: AttachmentName, refusesWriteOpen: false, refusesDelete: true));
        RtlHost.Files = files;

        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.Equal(0, check.Dialog.CheckAttachments());

        Assert.Equal(1, files.StagedWriteCount);
        Assert.True(File.Exists(check.Attachment));
        Assert.Empty(check.EmailInFiles());
        Assert.Equal(0, check.Dialog.FoundEmailGamesList.Items.Count);

        check.Dialog.ResetSearch();
        Assert.Equal(0, check.Dialog.CheckAttachments());

        Assert.Equal(2, files.StagedWriteCount);
        Assert.True(File.Exists(check.Attachment));
        Assert.Empty(check.EmailInFiles());
    }

    // The move into EmailIn is refused and the write-back into the attachment folder lands.
    // Three polls stage the attachment once, and ResetSearch plus a fourth poll stage it again.
    [PbemSendHostTests.PbemTurnFact]
    public void ARefusedMoveStagesTheAttachmentOnceUntilResetSearch()
    {
        using CheckEmail check = new(localAddress: null);
        CountingFiles files = new(new RefusingMoveFiles(RtlHost.Files));
        RtlHost.Files = files;

        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.Equal(0, check.Dialog.CheckAttachments());

        Assert.Equal(1, files.StagedWriteCount);
        Assert.True(File.Exists(check.Attachment));
        Assert.Empty(check.EmailInFiles());
        Assert.Equal(0, check.Dialog.FoundEmailGamesList.Items.Count);

        check.Dialog.ResetSearch();
        Assert.Equal(0, check.Dialog.CheckAttachments());

        Assert.Equal(2, files.StagedWriteCount);
        Assert.True(File.Exists(check.Attachment));
        Assert.Empty(check.EmailInFiles());
    }

    // A refused delete skips the attachment at its stamp. A changed file at the same name is read
    // again. When that file is no turn, the poll does not stage it, and the poll after that skips it.
    [PbemSendHostTests.PbemTurnFact]
    public void AChangedFileAtARefusedNameStagesOnTheNextPoll()
    {
        using CheckEmail check = new(localAddress: null);
        CountingFiles files = new(new RefusingFiles(RtlHost.Files, name: AttachmentName, refusesWriteOpen: false, refusesDelete: true));
        RtlHost.Files = files;

        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.Equal(1, files.StagedWriteCount);
        Assert.True(File.Exists(check.Attachment));

        File.WriteAllText(check.Attachment, contents: "not a turn file");
        Assert.Equal(0, check.Dialog.CheckAttachments());

        Assert.Equal(1, files.StagedWriteCount);
        Assert.True(File.Exists(check.Attachment));
        Assert.Empty(check.EmailInFiles());
        int opens = files.OpenCount;
        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.Equal(opens, files.OpenCount);
    }

    // A file that is no turn stays in the attachment folder. The next poll does not open it.
    // Replacing it with the same length and a new last-change time opens it again. ResetSearch
    // reads it again, because opening the window asks for a new look.
    [PbemSendHostTests.PbemTurnFact]
    public void AFileThatIsNoTurnIsSkippedUntilItsLengthOrLastChangeChanges()
    {
        using CheckEmail check = new(localAddress: null);
        byte[] first = "not a turn file!!"u8.ToArray();
        byte[] replacement = "NOT A TURN FILE!!"u8.ToArray();
        Assert.Equal(first.Length, replacement.Length);
        File.WriteAllBytes(check.Attachment, bytes: first);
        CountingFiles files = new(RtlHost.Files);
        RtlHost.Files = files;

        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.Equal(0, files.StagedWriteCount);
        Assert.Equal(first, File.ReadAllBytes(check.Attachment));
        Assert.Empty(check.EmailInFiles());
        int opens = files.OpenCount;
        Assert.True(opens > 0);

        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.Equal(opens, files.OpenCount);

        check.Dialog.ResetSearch();
        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.True(files.OpenCount > opens);
        opens = files.OpenCount;

        File.WriteAllBytes(check.Attachment, bytes: replacement);
        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.True(files.OpenCount > opens);
        Assert.Equal(0, files.StagedWriteCount);
        Assert.Equal(replacement, File.ReadAllBytes(check.Attachment));
        Assert.Empty(check.EmailInFiles());
    }

    // A last-change time that moves backward is a different stamp, so the file is read again.
    [PbemSendHostTests.PbemTurnFact]
    public void AClockThatGoesBackIsReadAgain()
    {
        using CheckEmail check = new(localAddress: null);
        File.WriteAllText(check.Attachment, contents: "not a turn file");
        CountingFiles files = new(RtlHost.Files);
        RtlHost.Files = files;

        Assert.Equal(0, check.Dialog.CheckAttachments());
        int opens = files.OpenCount;
        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.Equal(opens, files.OpenCount);

        DateTime current = File.GetLastWriteTimeUtc(check.Attachment);
        File.SetLastWriteTimeUtc(check.Attachment, lastWriteTimeUtc: current.AddDays(-1));
        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.True(files.OpenCount > opens);
        Assert.Equal(0, files.StagedWriteCount);
        Assert.True(File.Exists(check.Attachment));
    }

    // The attachment folder going away lists nothing and drops the memory. The file is read again
    // when the folder comes back. Nothing is written into EmailIn.
    [PbemSendHostTests.PbemTurnFact]
    public void AMissingAttachmentFolderIsSkippedAndTheFileIsReadWhenItReturns()
    {
        using CheckEmail check = new(localAddress: null);
        File.WriteAllText(check.Attachment, contents: "not a turn file");
        CountingFiles files = new(RtlHost.Files);
        RtlHost.Files = files;
        string folder = Path.GetDirectoryName(check.Attachment)!;

        Assert.Equal(0, check.Dialog.CheckAttachments());
        int opens = files.OpenCount;
        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.Equal(opens, files.OpenCount);

        File.Delete(check.Attachment);
        Directory.Delete(folder);
        Assert.Equal(0, check.Dialog.CheckAttachments());

        _ = Directory.CreateDirectory(folder);
        File.WriteAllText(check.Attachment, contents: "not a turn file");
        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.True(files.OpenCount > opens);
        Assert.Equal(0, files.StagedWriteCount);
        Assert.Empty(check.EmailInFiles());
    }

    // The last-change time reported after the read is not the time the listing saw. The poll does
    // not remember the file, and the next poll reads it again.
    [PbemSendHostTests.PbemTurnFact]
    public void AFileStillBeingWrittenIsNotRemembered()
    {
        using CheckEmail check = new(localAddress: null);
        File.WriteAllText(check.Attachment, contents: "not a turn file");
        StampMovesAfterOpen files = new(RtlHost.Files);
        RtlHost.Files = files;

        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.Equal(1, files.Opens);
        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.Equal(2, files.Opens);
        Assert.True(File.Exists(check.Attachment));
        Assert.Empty(check.EmailInFiles());
    }

    // Two listed names that differ only in case are two cache entries. Changing one reads that
    // one again. This runs on every host through a file service that keeps both names.
    [PbemSendHostTests.PbemTurnFact]
    public void TwoNamesThatDifferOnlyInCaseStaySeparate()
    {
        using CheckEmail check = new(localAddress: null);
        File.Delete(check.Attachment);
        CaseTwinFiles files = new(RtlHost.Files);
        DateTime modified = new(year: 2010, month: 1, day: 1, hour: 0, minute: 0, second: 0, kind: DateTimeKind.Utc);
        files.Add(name: "Twin.asg", bytes: "UPPER-NOT-A-TURN"u8.ToArray(), modified: modified);
        files.Add(name: "twin.asg", bytes: "lower-not-a-turn"u8.ToArray(), modified: modified);
        RtlHost.Files = files;

        Assert.Equal(0, check.Dialog.CheckAttachments());
        int first = files.Opened.Count;
        Assert.Contains("Twin.asg", collection: files.Opened);
        Assert.Contains("twin.asg", collection: files.Opened);
        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.Equal(first, files.Opened.Count);

        files.Add(name: "twin.asg", bytes: "LOWER-NOT-A-TURN"u8.ToArray(), modified: modified.AddHours(1));
        Assert.Equal(0, check.Dialog.CheckAttachments());
        string[] added = [.. files.Opened.Skip(first)];
        Assert.NotEmpty(added);
        Assert.All(added, name => Assert.Equal("twin.asg", name));
        Assert.Empty(check.EmailInFiles());
    }

    // One file that is no turn. A new last-change time, with the same bytes, is read again.
    // New content of another length is read again too. This is an ordinary folder, one name.
    [PbemSendHostTests.PbemTurnFact]
    public void ANewLastChangeTimeOrANewLengthReadsTheFileAgain()
    {
        using CheckEmail check = new(localAddress: null);
        byte[] first = "not a turn file"u8.ToArray();
        File.WriteAllBytes(check.Attachment, bytes: first);
        CountingFiles files = new(RtlHost.Files);
        RtlHost.Files = files;

        Assert.Equal(0, check.Dialog.CheckAttachments());
        int opens = files.OpenCount;
        Assert.True(opens > 0);
        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.Equal(opens, files.OpenCount);

        DateTime current = File.GetLastWriteTimeUtc(check.Attachment);
        File.SetLastWriteTimeUtc(check.Attachment, lastWriteTimeUtc: current.AddHours(5));
        Assert.Equal(first, File.ReadAllBytes(check.Attachment));
        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.True(files.OpenCount > opens, userMessage: "a new last-change time was not read");
        opens = files.OpenCount;
        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.Equal(opens, files.OpenCount);

        byte[] longer = "not a turn file, longer"u8.ToArray();
        Assert.True(longer.Length > first.Length);
        File.WriteAllBytes(check.Attachment, bytes: longer);
        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.True(files.OpenCount > opens, userMessage: "a new length was not read");
        Assert.Equal(0, files.StagedWriteCount);
        Assert.Equal(longer, File.ReadAllBytes(check.Attachment));
        Assert.Empty(check.EmailInFiles());
    }

    // The game lists one name when two spellings differ only in case. The winner is the
    // ordinal-first name the volume stored (platform.md section 7). The poll reads that name.
    // A new time on the spelling the listing left out does not change the stamp, so nothing
    // is read. A new time on the listed name is read again. A volume that stores one file
    // has that file as the listed name.
    [PbemSendHostTests.PbemTurnFact]
    public void AListingFoldsCaseTwinsToTheOrdinalFirstName()
    {
        using CheckEmail check = new(localAddress: null);
        File.Delete(check.Attachment);
        string folder = Path.GetDirectoryName(check.Attachment)!;
        string upperPath = Path.Combine(folder, "CaseTwin.asg");
        string lowerPath = Path.Combine(folder, "casetwin.asg");
        File.WriteAllBytes(upperPath, bytes: "UPPER-NOT-A-TURN"u8.ToArray());
        File.WriteAllBytes(lowerPath, bytes: "lower-not-a-turn"u8.ToArray());

        string[] stored = [.. Directory.EnumerateFiles(folder)
            .Select(Path.GetFileName)
            .OfType<string>()
            .Where(static name => name.Equals("casetwin.asg", comparisonType: StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)];
        Assert.True(stored.Length is 1 or 2, userMessage: $"stored spellings {stored.Length}");
        string winner = stored[0];
        string? other = stored.Length == 2 ? stored[1] : null;
        if (other is not null)
        {
            Assert.Equal("CaseTwin.asg", winner);
            Assert.Equal("casetwin.asg", other);
            Assert.False(File.ReadAllBytes(upperPath).AsSpan().SequenceEqual(File.ReadAllBytes(lowerPath)));
        }

        string gameFolder = RtlHost.Files.UserFolder("Attachments") ?? throw new InvalidOperationException("The attachment folder is not in the user directory.");
        string[] listed = TwinNames(RtlHost.Files.FindEntries($"{gameFolder}\\*.asg", attributes: DelphiFiles.faDirectory));
        Assert.Equal(winner, Assert.Single(listed));

        OpenLog files = new(RtlHost.Files);
        RtlHost.Files = files;
        Assert.Equal(0, check.Dialog.CheckAttachments());
        string[] opened = TwinNames(files.Names);
        Assert.Equal(winner, Assert.Single(opened));
        int mark = files.Names.Count;
        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.Equal(mark, files.Names.Count);
        Assert.Equal(0, files.StagedWriteCount);
        Assert.Empty(check.EmailInFiles());

        if (other is not null)
        {
            DateTime listedTime = ListedTwinTime(gameFolder, winner: winner);
            File.SetLastWriteTimeUtc(Path.Combine(folder, other), lastWriteTimeUtc: DateTime.UtcNow.AddDays(-2));
            Assert.Equal(listedTime, ListedTwinTime(gameFolder, winner: winner));
            Assert.Equal(0, check.Dialog.CheckAttachments());
            Assert.Equal(mark, files.Names.Count);
        }

        File.SetLastWriteTimeUtc(Path.Combine(folder, winner), lastWriteTimeUtc: DateTime.UtcNow.AddDays(-3));
        Assert.Equal(0, check.Dialog.CheckAttachments());
        string[] added = TwinNames(files.Names.Skip(mark));
        Assert.Equal(winner, Assert.Single(added));
        Assert.Empty(check.EmailInFiles());
    }

    // The file is a turn for another address. The second poll does not open it. The address of
    // the seat makes the same file a turn, and that poll moves it.
    [PbemSendHostTests.PbemTurnFact]
    public void ATurnOfAnotherPlayerIsReadAgainWhenTheAddressChanges()
    {
        using CheckEmail check = new(localAddress: "nobody@example.invalid");
        string seat;
        using (StrategicMap map = check.Dialog.UI.Engine.CreatePreviewHsm<StrategicMap>(check.Attachment, profile: GameProfile.WorldMap)
            ?? throw new InvalidOperationException("The turn file does not load."))
        {
            Player seatPlayer = map.Players.GetPlayers(map.CurrentPlayer);
            EmailGame incomingGame = seatPlayer.PbemSettings.EmailGame;
            seat = incomingGame.EmailAddress;
        }

        CountingFiles files = new(RtlHost.Files);
        RtlHost.Files = files;
        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.Equal(0, files.StagedWriteCount);
        Assert.True(File.Exists(check.Attachment));
        int opens = files.OpenCount;
        Assert.True(opens > 0);
        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.Equal(opens, files.OpenCount);

        check.Dialog.UI.Engine.Registry.SetLocalEmailAddress(seat);
        Assert.Equal(1, check.Dialog.CheckAttachments());
        Assert.False(File.Exists(check.Attachment));
        Assert.Equal(check.GameName + ".asg", Assert.Single(check.Dialog.FoundEmailGamesList.Items));
    }

    // The fixture turn stores unique id 0, and a stored game never matches that id. This test writes
    // the same turn back with a non-zero id. A stored game with that id and a later day leaves the
    // file in place. The second poll does not open it. A day behind the file makes the same file
    // due, and that poll moves it.
    [PbemSendHostTests.PbemTurnFact]
    public void ATurnThatIsNotDueYetIsReadAgainWhenTheDayChanges()
    {
        using CheckEmail check = new(localAddress: null);
        GameEngine engine = check.Dialog.UI.Engine;
        const int uniqueId = 12_345;
        const int uniqueLocalId = 7;
        string name;
        string address;
        // A preview has no map levels, so the write is a full read of the same turn.
        StrategicMap loaded = engine.RetrieveFromTree<StrategicMap>(FileBoundary.OpenOrRaise(check.Attachment, profile: GameProfile.WorldMap), progress: null)
            ?? throw new InvalidOperationException("The turn file does not load.");
        using (loaded)
        {
            Player seatPlayer = loaded.Players.GetPlayers(loaded.CurrentPlayer);
            EmailGame incoming = seatPlayer.PbemSettings.EmailGame;
            Assert.Equal(PbemPlayerStatuses.NewTurn, seatPlayer.PbemSettings.Status & PbemPlayerStatuses.NewTurn);
            incoming.UniqueId = uniqueId;
            incoming.UniqueLocalId = uniqueLocalId;
            name = incoming.Name;
            address = incoming.EmailAddress;
            engine.StoreInFile(check.Attachment, objectValue: loaded, progress: null, profile: GameProfile.WorldMap);
        }

        using (StrategicMap saved = engine.CreatePreviewHsm<StrategicMap>(check.Attachment, profile: GameProfile.WorldMap)
            ?? throw new InvalidOperationException("The written turn does not load."))
        {
            Player seatPlayer = saved.Players.GetPlayers(saved.CurrentPlayer);
            EmailGame incoming = seatPlayer.PbemSettings.EmailGame;
            Assert.Equal(uniqueId, incoming.UniqueId);
            Assert.Equal(uniqueLocalId, incoming.UniqueLocalId);
            Assert.Equal(PbemPlayerStatuses.NewTurn, seatPlayer.PbemSettings.Status & PbemPlayerStatuses.NewTurn);
            Assert.Equal(PlayerConnectionType.Email, saved.ConnectionType);
        }

        EmailGame local = engine.EmailGames.CreateEmailGame(name, emailAddress: address);
        local.UniqueLocalId = uniqueLocalId;
        local.UniqueId = uniqueId;
        local.LastDay = int.MaxValue;

        CountingFiles files = new(RtlHost.Files);
        RtlHost.Files = files;
        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.Equal(0, files.StagedWriteCount);
        Assert.True(File.Exists(check.Attachment));
        int opens = files.OpenCount;
        Assert.True(opens > 0);
        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.Equal(opens, files.OpenCount);

        local.LastDay = -1;
        Assert.Equal(1, check.Dialog.CheckAttachments());
        Assert.False(File.Exists(check.Attachment));
        Assert.Equal(check.GameName + ".asg", Assert.Single(check.Dialog.FoundEmailGamesList.Items));
    }

    // On Windows a real handle with FileShare.None blocks the second open of the turn.
    // On Linux and macOS the same handle is taken during that open, and those systems do not
    // have to block it. The poll reads the bytes once and takes the turn, so the second open
    // does not run on any system.
    [PbemSendHostTests.PbemTurnFact]
    public void AWindowsShareNoneLockOnTheSecondOpenDoesNotKeepTheTurn()
    {
        using CheckEmail check = new(localAddress: null);
        ShareLockOnOpen files = new(RtlHost.Files, lockedOpen: 2);
        RtlHost.Files = files;

        int moved = check.Dialog.CheckAttachments();
        bool attachmentThere = File.Exists(check.Attachment);
        Assert.True(
            moved == 1 && files.Opens == 1 && !attachmentThere,
            userMessage: $"moved {moved}, attachment opens {files.Opens}, attachment there {attachmentThere}");
        Assert.Equal(check.GameName + ".asg", Assert.Single(check.Dialog.FoundEmailGamesList.Items));
    }

    // Opening the window again clears the memory of files that were no turn, so the next poll reads them.
    [PbemSendHostTests.PbemTurnFact]
    public void ResetSearchReadsARememberedNonTurnAgain()
    {
        using CheckEmail check = new(localAddress: null);
        File.WriteAllText(check.Attachment, contents: "not a turn file");
        CountingFiles files = new(RtlHost.Files);
        RtlHost.Files = files;

        Assert.Equal(0, check.Dialog.CheckAttachments());
        int opens = files.OpenCount;
        Assert.True(opens > 0);
        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.Equal(opens, files.OpenCount);

        check.Dialog.ResetSearch();
        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.True(files.OpenCount > opens, userMessage: $"opens before ResetSearch {opens}, after {files.OpenCount}");
        Assert.Equal(0, files.StagedWriteCount);
        Assert.True(File.Exists(check.Attachment));
    }

    // A listed size of int.MinValue is what a file of 2 GiB through 4 GiB minus one byte stores
    // in the directory entry. The poll does not throw, and a file that sorts after it is read.
    [PbemSendHostTests.PbemTurnFact]
    public void AListedFileOfTwoGigabytesDoesNotEndThePoll()
    {
        using CheckEmail check = new(localAddress: null);
        File.Delete(check.Attachment);
        string folder = Path.GetDirectoryName(check.Attachment)!;
        File.WriteAllText(Path.Combine(folder, "aaa-before.asg"), contents: "not a turn");
        File.WriteAllBytes(Path.Combine(folder, "m-two-gigabytes.asg"), bytes: [1, 2, 3]);
        File.WriteAllText(Path.Combine(folder, "zzz-after.asg"), contents: "not a turn either");
        ListedSizeFiles files = new(RtlHost.Files, name: "m-two-gigabytes.asg", listedSize: int.MinValue);
        RtlHost.Files = files;

        Exception? error = Record.Exception(() => check.Dialog.CheckAttachments());
        bool after = files.Opened.Exists(static name => string.Equals(name, "zzz-after.asg", comparisonType: StringComparison.OrdinalIgnoreCase));
        bool hugeOpened = files.Opened.Exists(static name => string.Equals(name, "m-two-gigabytes.asg", comparisonType: StringComparison.OrdinalIgnoreCase));
        Assert.True(
            error is null && after && !hugeOpened,
            userMessage: $"error {(error is null ? "none" : error.GetType().Name + " " + error.Message)} opened [{string.Join(separator: ", ", values: files.Opened)}]");
        Assert.Equal(0, check.Dialog.FoundEmailGamesList.Items.Count);
    }

    // A folder's read-only attribute does not refuse a delete on Windows. On Linux and macOS,
    // Environment.IsPrivilegedProcess is true when the effective user id is 0, and that process
    // ignores file modes. Either case skips. The file-service delete test covers the refusal
    // those hosts do not produce from a folder mode.
    private sealed class UnixReadOnlyFolderFactAttribute : FactAttribute
    {
        public UnixReadOnlyFolderFactAttribute()
        {
            if (OperatingSystem.IsWindows())
            {
                Skip = "A folder's read-only attribute does not refuse a delete on Windows.";
            }
            else if (Environment.IsPrivilegedProcess)
            {
                Skip = "A privileged process ignores file modes, so a read-only folder does not refuse a delete.";
            }
            else if (ConfiguredPaths.ConfiguredFullGameRoot is null)
            {
                Skip = ConfiguredPaths.MissingGameRootEnvironmentMessage;
            }
            else if (TestData.MissingSaveMessage(TestData.PbemStartName) is { } missing)
            {
                Skip = missing;
            }
        }
    }

    private static void SetDirectoryMode(string folder, bool writable)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
        if (writable)
        {
            mode |= UnixFileMode.UserWrite;
        }

        File.SetUnixFileMode(folder, mode: mode);
    }

    // The rename of the staged copy fails, and the write-back of the original fails too. The
    // kept copy moves to a name staging never uses, and the message and the log name its host path.
    [PbemSendHostTests.PbemTurnFact]
    public void AFailedRenameAndAFailedWriteBackKeepTheStagedCopyAndSayWhere()
    {
        using CheckEmail check = new(localAddress: null);
        byte[] originalBytes = File.ReadAllBytes(check.Attachment);
        Action<string> savedMessages = LegacyApplication.MessageHandler;
        List<string> messages = [];
        WarningLogger logger = new();
        using (logger.Isolate())
        {
            LegacyApplication.MessageHandler = messages.Add;
            try
            {
                RtlHost.Files = new FailedRestoreFiles(RtlHost.Files);
                Assert.Equal(0, check.Dialog.CheckAttachments());
                Assert.Empty(check.Dialog.FoundEmailGamesList.Items);
                Assert.False(File.Exists(check.Attachment));
                string keptName = $"{check.GameName}.kept.asg";
                Assert.Equal([keptName], check.EmailInFiles());
                string kept = Path.Combine(check.User, "EmailIn", keptName);
                Assert.True(File.Exists(kept));
                Assert.Equal(originalBytes, File.ReadAllBytes(kept));
                string text = string.Format(CultureInfo.InvariantCulture, format: KeptTurnFileFormat, arg0: kept);
                Assert.Equal([text], messages);
                Assert.Contains(text, collection: logger.Texts);
            }
            finally
            {
                LegacyApplication.MessageHandler = savedMessages;
            }
        }
    }

    // When the first kept name already exists, a later double failure picks a free number and
    // leaves the earlier kept copy untouched.
    [PbemSendHostTests.PbemTurnFact]
    public void ASecondDoubleFailurePicksAFreeKeptNumber()
    {
        using CheckEmail check = new(localAddress: null);
        byte[] originalBytes = File.ReadAllBytes(check.Attachment);
        Action<string> savedMessages = LegacyApplication.MessageHandler;
        List<string> messages = [];
        WarningLogger logger = new();
        using (logger.Isolate())
        {
            LegacyApplication.MessageHandler = messages.Add;
            try
            {
                RtlHost.Files = new FailedRestoreFiles(RtlHost.Files);
                Assert.Equal(0, check.Dialog.CheckAttachments());
                File.WriteAllBytes(check.Attachment, bytes: originalBytes);
                Assert.Equal(0, check.Dialog.CheckAttachments());

                string firstName = $"{check.GameName}.kept.asg";
                string secondName = $"{check.GameName}.kept.2.asg";
                string first = Path.Combine(check.User, "EmailIn", firstName);
                string second = Path.Combine(check.User, "EmailIn", secondName);
                Assert.Equal([.. new[] { firstName, secondName }.Order(StringComparer.Ordinal)], check.EmailInFiles());
                Assert.Equal(originalBytes, File.ReadAllBytes(first));
                Assert.Equal(originalBytes, File.ReadAllBytes(second));
                string secondText = string.Format(CultureInfo.InvariantCulture, format: KeptTurnFileFormat, arg0: second);
                Assert.Equal(2, messages.Count);
                Assert.Equal(secondText, messages[1]);
                Assert.Contains(secondText, collection: logger.Texts);
            }
            finally
            {
                LegacyApplication.MessageHandler = savedMessages;
            }
        }
    }

    // After a double failure, a later attachment of the same name that fails validation stages
    // and discards its own temporary without touching the kept copy named in the message.
    [PbemSendHostTests.PbemTurnFact]
    public void ALaterInvalidAttachmentOfTheSameNameLeavesTheKeptCopyInPlace()
    {
        using CheckEmail check = new(localAddress: null);
        byte[] originalBytes = File.ReadAllBytes(check.Attachment);
        Action<string> savedMessages = LegacyApplication.MessageHandler;
        List<string> messages = [];
        WarningLogger logger = new();
        using (logger.Isolate())
        {
            LegacyApplication.MessageHandler = messages.Add;
            try
            {
                RtlHost.Files = new FailedRestoreFiles(RtlHost.Files);
                Assert.Equal(0, check.Dialog.CheckAttachments());
                string message = Assert.Single(messages);
                int placeholderIndex = KeptTurnFileFormat.IndexOf("{0}", comparisonType: StringComparison.Ordinal);
                string prefix = KeptTurnFileFormat[..placeholderIndex];
                string suffix = KeptTurnFileFormat[(placeholderIndex + 3)..];
                Assert.StartsWith(prefix, message, comparisonType: StringComparison.Ordinal);
                Assert.EndsWith(suffix, message, comparisonType: StringComparison.Ordinal);
                string reportedPath = message[prefix.Length..^suffix.Length];
                Assert.True(File.Exists(reportedPath), userMessage: $"Kept copy missing before the second check: {reportedPath}");

                // A later attachment with the same file name fails validation (for example a partial write).
                File.WriteAllText(check.Attachment, contents: "not a turn file");
                Assert.Equal(0, check.Dialog.CheckAttachments());

                Assert.True(File.Exists(reportedPath), userMessage: $"The later invalid attachment removed the kept copy: {reportedPath}");
                Assert.Equal(originalBytes, File.ReadAllBytes(reportedPath));
                Assert.True(File.Exists(check.Attachment));
                string expectedPath = Path.Combine(check.User, "EmailIn", $"{check.GameName}.kept.asg");
                Assert.Equal(expectedPath, reportedPath);
                Assert.Equal([$"{check.GameName}.kept.asg"], check.EmailInFiles());
            }
            finally
            {
                LegacyApplication.MessageHandler = savedMessages;
            }
        }
    }

    // When the destination replacement, the write-back and the kept rename all fail, the staged
    // copy stays at its staging name. A later Check E-mail with the same attachment name skips
    // that attachment, logs and shows the staged path and leaves the staged copy's bytes unchanged.
    [PbemSendHostTests.PbemTurnFact]
    public void ATripleFailureLeavesTheStagedCopyProtectedOnLaterChecks()
    {
        using CheckEmail check = new(localAddress: null);
        byte[] originalBytes = File.ReadAllBytes(check.Attachment);
        Action<string> savedMessages = LegacyApplication.MessageHandler;
        List<string> messages = [];
        WarningLogger logger = new();
        using (logger.Isolate())
        {
            LegacyApplication.MessageHandler = messages.Add;
            try
            {
                RtlHost.Files = new FailedRestoreFiles(RtlHost.Files, refusesKeptRename: true);
                Assert.Equal(0, check.Dialog.CheckAttachments());
                Assert.Empty(check.Dialog.FoundEmailGamesList.Items);
                Assert.False(File.Exists(check.Attachment));
                string stagedName = AttachmentName + StagingSuffix;
                string staged = Path.Combine(check.User, "EmailIn", stagedName);
                Assert.Equal([stagedName], check.EmailInFiles());
                Assert.Equal(originalBytes, File.ReadAllBytes(staged));
                string keptMessage = string.Format(CultureInfo.InvariantCulture, format: KeptTurnFileFormat, arg0: staged);
                Assert.Equal([keptMessage], messages);
                Assert.Contains(keptMessage, collection: logger.Texts);

                int loggedBefore = logger.Texts.Count;
                File.WriteAllText(check.Attachment, contents: "not a turn file");
                Assert.Equal(0, check.Dialog.CheckAttachments());

                Assert.True(File.Exists(staged), userMessage: $"The later check removed the staged copy: {staged}");
                Assert.Equal(originalBytes, File.ReadAllBytes(staged));
                Assert.True(File.Exists(check.Attachment));
                Assert.Equal([stagedName], check.EmailInFiles());
                string expectedSkip = $"Check E-mail skipped {check.Attachment} because an earlier copy is still at {staged}. Move that file out of EmailIn to receive {check.Attachment}.";
                Assert.Contains(expectedSkip, collection: logger.Texts.Skip(loggedBefore));
                Assert.Equal(2, messages.Count);
                Assert.Equal(expectedSkip, messages[1]);
            }
            finally
            {
                LegacyApplication.MessageHandler = savedMessages;
            }
        }
    }

    // DlgUpdate polls CheckAttachments every 151 frames while Check E-mail stays open. A leftover
    // staged copy is reported once per dialog opening, and again after ResetSearch.
    [PbemSendHostTests.PbemTurnFact]
    public void ALeftoverStagedCopyIsReportedOnceUntilResetSearch()
    {
        using CheckEmail check = new(localAddress: null);
        string emailIn = Path.Combine(check.User, "EmailIn");
        _ = Directory.CreateDirectory(emailIn);
        string stagedName = AttachmentName + StagingSuffix;
        string staged = Path.Combine(emailIn, stagedName);
        File.WriteAllText(staged, contents: "earlier turn");

        Action<string> savedMessages = LegacyApplication.MessageHandler;
        List<string> messages = [];
        WarningLogger logger = new();
        using (logger.Isolate())
        {
            LegacyApplication.MessageHandler = messages.Add;
            try
            {
                Assert.Equal(0, check.Dialog.CheckAttachments());
                Assert.Equal(0, check.Dialog.CheckAttachments());
                Assert.Equal(0, check.Dialog.CheckAttachments());

                string expectedSkip = $"Check E-mail skipped {check.Attachment} because an earlier copy is still at {staged}. Move that file out of EmailIn to receive {check.Attachment}.";
                Assert.Equal([expectedSkip], messages);
                Assert.Equal(1, logger.Texts.Count(text => text == expectedSkip));
                Assert.Equal("earlier turn", File.ReadAllText(staged));
                Assert.True(File.Exists(check.Attachment));

                check.Dialog.ResetSearch();
                Assert.Equal(0, check.Dialog.CheckAttachments());

                Assert.Equal([expectedSkip, expectedSkip], messages);
                Assert.Equal(2, logger.Texts.Count(text => text == expectedSkip));
            }
            finally
            {
                LegacyApplication.MessageHandler = savedMessages;
            }
        }
    }

    // An interrupted FileBoundary.Save leaves an .openaow-tmp file in EmailIn. Check E-mail uses
    // its own staging suffix, so that leftover save temporary does not block incoming turns.
    [PbemSendHostTests.PbemTurnFact]
    public void ALeftoverSaveTemporaryDoesNotBlockCheckEmail()
    {
        using CheckEmail check = new(localAddress: null);
        string emailIn = Path.Combine(check.User, "EmailIn");
        _ = Directory.CreateDirectory(emailIn);
        string leftoverName = AttachmentName + ".openaow-tmp";
        string leftover = Path.Combine(emailIn, leftoverName);
        File.WriteAllText(leftover, contents: "interrupted save");

        Assert.Equal(1, check.Dialog.CheckAttachments());

        string moved = $"{check.GameName}.asg";
        Assert.Equal(moved, Assert.Single(check.Dialog.FoundEmailGamesList.Items));
        Assert.True(File.Exists(Path.Combine(emailIn, moved)));
        Assert.False(File.Exists(check.Attachment));
        Assert.Equal("interrupted save", File.ReadAllText(leftover));
    }

    // After a triple failure leaves the staged copy in EmailIn, a FileBoundary.Replace on the
    // EmailIn turn file uses .openaow-tmp and leaves Check E-mail's staged copy unchanged.
    [PbemSendHostTests.PbemTurnFact]
    public void ASaveReplaceAfterATripleFailureLeavesTheStagedCopyUnchanged()
    {
        using CheckEmail check = new(localAddress: null);
        byte[] originalBytes = File.ReadAllBytes(check.Attachment);
        Action<string> savedMessages = LegacyApplication.MessageHandler;
        List<string> messages = [];
        WarningLogger logger = new();
        using (logger.Isolate())
        {
            LegacyApplication.MessageHandler = messages.Add;
            try
            {
                IFileSystem realFiles = RtlHost.Files;
                RtlHost.Files = new FailedRestoreFiles(realFiles, refusesKeptRename: true);
                Assert.Equal(0, check.Dialog.CheckAttachments());
                string message = Assert.Single(messages);
                int placeholderIndex = KeptTurnFileFormat.IndexOf("{0}", comparisonType: StringComparison.Ordinal);
                string prefix = KeptTurnFileFormat[..placeholderIndex];
                string suffix = KeptTurnFileFormat[(placeholderIndex + 3)..];
                Assert.StartsWith(prefix, message, comparisonType: StringComparison.Ordinal);
                Assert.EndsWith(suffix, message, comparisonType: StringComparison.Ordinal);
                string reportedPath = message[prefix.Length..^suffix.Length];
                Assert.True(File.Exists(reportedPath), userMessage: $"Staged copy missing before replace: {reportedPath}");

                RtlHost.Files = realFiles;
                FileBoundary.Replace(RtlHost.Files, fileName: $"{check.StartupDirectory}EmailIn\\{AttachmentName}", bytes: "saved turn"u8.ToArray());

                Assert.True(File.Exists(reportedPath), userMessage: $"FileBoundary.Replace destroyed the staged copy: {reportedPath}");
                Assert.Equal(originalBytes, File.ReadAllBytes(reportedPath));
                Assert.Equal(Path.Combine(check.User, "EmailIn", AttachmentName + StagingSuffix), reportedPath);
            }
            finally
            {
                LegacyApplication.MessageHandler = savedMessages;
            }
        }
    }

    private static void AssertMoved(Func<string, string> setting)
    {
        using CheckEmail check = new(localAddress: null, setting: setting);

        Assert.Equal(1, check.Dialog.CheckAttachments());

        string moved = $"{check.GameName}.asg";
        Assert.Equal(moved, Assert.Single(check.Dialog.FoundEmailGamesList.Items));
        Assert.True(File.Exists(Path.Combine(check.User, "EmailIn", moved)), userMessage: $"no turn file in {Path.Combine(check.User, "EmailIn")}");
        Assert.False(File.Exists(check.Attachment));
        Assert.Equal([moved], check.EmailInFiles());

        // Nothing is left to move, and the list keeps its one entry.
        Assert.Equal(0, check.Dialog.CheckAttachments());
        Assert.Equal(moved, Assert.Single(check.Dialog.FoundEmailGamesList.Items));
        Assert.Equal([moved], check.EmailInFiles());
    }

    private static void AssertStaysTwice(CheckEmail check)
    {
        for (int round = 1; round <= 2; round++)
        {
            Assert.Equal(0, check.Dialog.CheckAttachments());
            Assert.True(File.Exists(check.Attachment), userMessage: $"round {round}: the attachment is gone");
            Assert.Empty(check.EmailInFiles());
            Assert.Equal(0, check.Dialog.FoundEmailGamesList.Items.Count);
        }
    }

    private static bool CanOpenForWriting(string file)
    {
        try
        {
            using FileStream stream = File.Open(file, mode: FileMode.Open, access: FileAccess.ReadWrite);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool CanCreateIn(string folder)
    {
        string probe = Path.Combine(folder, "write-probe.tmp");
        try
        {
            File.WriteAllText(probe, contents: "");
            File.Delete(probe);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    // The spellings of casetwin.asg in a listing or an open log, in ordinal order.
    private static string[] TwinNames(IEnumerable<string> names)
        => [.. names
            .Where(static name => name.Equals("casetwin.asg", comparisonType: StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)];

    private static string[] TwinNames(IEnumerable<RtlFileEntry> entries)
        => TwinNames(entries
            .Where(static entry => (entry.Attribute & DelphiFiles.faDirectory) == 0)
            .Select(static entry => entry.Name));

    // The last-change time the game listing stores for the one kept spelling.
    private static DateTime ListedTwinTime(string gameFolder, string winner)
    {
        RtlFileEntry entry = Assert.Single(
            RtlHost.Files.FindEntries($"{gameFolder}\\*.asg", attributes: DelphiFiles.faDirectory),
            predicate: candidate => (candidate.Attribute & DelphiFiles.faDirectory) == 0
                && string.Equals(candidate.Name, winner, comparisonType: StringComparison.Ordinal));
        return entry.Modified;
    }

    // One installed session with the turn file in <user>/Attachments and the settings Check E-mail
    // reads. A null local address is the address of the turn file's current seat.
    private sealed class CheckEmail : IDisposable
    {
        private readonly InvariantFlowTests.InstalledSession _session = new();
        private readonly Component _owner = new(null);
        private readonly string _savedAddress;
        private readonly string _savedFolder;

        public CheckEmail(string? localAddress, Func<string, string>? setting = null)
        {
            User = RtlHost.Files.UserDirectory!;
            string folder = Path.Combine(User, "Attachments");
            _ = Directory.CreateDirectory(folder);
            Attachment = Path.Combine(folder, AttachmentName);
            File.Copy(PbemSendHostTests.PbemTurnFactAttribute.TurnFile, destFileName: Attachment);
            GameEngine engine = _session.Engine;
            StrategicMap map = engine.CreatePreviewHsm<StrategicMap>(Attachment, profile: GameProfile.WorldMap)
                ?? throw new InvalidOperationException($"The turn file does not load: {FileBoundary.LastFailure}");
            Player seat = map.Players.GetPlayers(map.CurrentPlayer)!;
            EmailGame game = seat.PbemSettings!.EmailGame!;
            GameName = game.Name;
            string seatAddress = game.EmailAddress;
            map.Dispose();

            _savedAddress = engine.Registry.GetLocalEmailAddress();
            _savedFolder = engine.Registry.GetAttachmentDirectory();
            engine.Registry.SetLocalEmailAddress(localAddress ?? seatAddress);
            engine.Registry.SetAttachmentDirectory((setting ?? (static _ => "Attachments"))(User));
            Dialog = new Pop3Dialog(new UIContext(engine));
            DialogControls.Fill(Dialog, owner: _owner);
        }

        public string User { get; }

        public string StartupDirectory => _session.Engine.StartupDirectory;

        public string Attachment { get; }

        public string GameName { get; }

        public Pop3Dialog Dialog { get; }

        // The turn files and staged copies in the user's EmailIn.
        public string[] EmailInFiles()
        {
            string emailIn = Path.Combine(User, "EmailIn");
            return Directory.Exists(emailIn)
                ? [.. Directory.EnumerateFiles(emailIn).Select(Path.GetFileName).OfType<string>()
                    .Where(static name => name.EndsWith(".asg", comparisonType: StringComparison.OrdinalIgnoreCase)
                        || name.EndsWith(".openaow-tmp", comparisonType: StringComparison.OrdinalIgnoreCase)
                        || name.EndsWith(StagingSuffix, comparisonType: StringComparison.OrdinalIgnoreCase))
                    .Order(StringComparer.Ordinal)]
                : [];
        }

        public void Dispose()
        {
            try
            {
                _session.Engine.Registry.SetLocalEmailAddress(_savedAddress);
                _session.Engine.Registry.SetAttachmentDirectory(_savedFolder);
                _owner.Dispose();
            }
            finally
            {
                _session.Dispose();
            }
        }
    }

    // A file service that refuses the write open or the delete of one file name, as a host
    // refuses a read-only file or a folder without write permission.
    private sealed class RefusingFiles(IFileSystem inner, string name, bool refusesWriteOpen, bool refusesDelete) : DelegatingFileSystem(inner)
    {
        private bool Names(string path) => path.EndsWith(name, comparisonType: StringComparison.OrdinalIgnoreCase);

        public override Stream Open(string path, FileOpenMode mode)
            => refusesWriteOpen && Names(path) && ((int)mode & 3) != 0
                ? throw new UnauthorizedAccessException($"Access to the path '{path}' is denied.")
                : base.Open(path, mode: mode);

        public override bool DeleteFile(string path) => !(refusesDelete && Names(path)) && base.DeleteFile(path);
    }

    // Counts the opens that write a staged copy in EmailIn.
    private sealed class CountingFiles(IFileSystem inner) : DelegatingFileSystem(inner)
    {
        public int StagedWriteCount { get; private set; }

        public int OpenCount { get; private set; }

        public override Stream Open(string path, FileOpenMode mode)
        {
            OpenCount++;
            if (mode == FileOpenMode.Create && path.EndsWith(StagingSuffix, comparisonType: StringComparison.OrdinalIgnoreCase))
            {
                StagedWriteCount++;
            }

            return base.Open(path, mode: mode);
        }
    }

    // A file service that refuses the move of the staged copy into EmailIn. The write-back
    // into the attachment folder lands, as FileBoundary.Replace through this service does.
    private sealed class RefusingMoveFiles(IFileSystem inner) : DelegatingFileSystem(inner)
    {
        public override bool ReplaceFile(string source, string target)
            => !source.EndsWith(StagingSuffix, comparisonType: StringComparison.OrdinalIgnoreCase)
                && base.ReplaceFile(source, target: target);
    }

    // The rename into EmailIn is refused, and so is the temporary the write-back creates next
    // to the original attachment. Optionally refuses renaming the staged copy to a kept name too.
    private sealed class FailedRestoreFiles(IFileSystem inner, bool refusesKeptRename = false) : DelegatingFileSystem(inner)
    {
        public override Stream Open(string path, FileOpenMode mode)
            => mode == FileOpenMode.Create && IsWriteBackTemporary(path)
                ? throw new UnauthorizedAccessException($"Access to the path '{path}' is denied.")
                : base.Open(path, mode: mode);

        public override bool ReplaceFile(string source, string target)
            => IsTemporary(target) && base.ReplaceFile(source, target: target);

        public override bool RenameFile(string source, string target)
            => !(refusesKeptRename && target.Contains(".kept.", comparisonType: StringComparison.OrdinalIgnoreCase))
                && base.RenameFile(source, target: target);

        private static bool IsWriteBackTemporary(string path)
            => path.Contains("Attachments", comparisonType: StringComparison.OrdinalIgnoreCase)
                && path.EndsWith(".openaow-tmp", comparisonType: StringComparison.OrdinalIgnoreCase);

        private static bool IsTemporary(string path)
            => path.EndsWith(".openaow-tmp", comparisonType: StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(StagingSuffix, comparisonType: StringComparison.OrdinalIgnoreCase);
    }

    // After the listing, the last-change time of the attachment moves backward. The read then
    // disagrees with the stamp, which is what an unfinished write looks like to the poll.
    private sealed class StampMovesAfterOpen(IFileSystem inner) : DelegatingFileSystem(inner), IFileSystem
    {
        public int Opens { get; private set; }

        public override Stream Open(string path, FileOpenMode mode)
        {
            if (NamesAttachment(path))
            {
                Opens++;
            }

            return base.Open(path, mode: mode);
        }

        DateTime? IFileSystem.LastWriteTime(string path)
        {
            DateTime? modified = Inner.LastWriteTime(path);
            return NamesAttachment(path) && Opens > 0 && modified is { } stamp
                ? stamp.AddHours(-3)
                : modified;
        }

        private static bool NamesAttachment(string path)
            => path.EndsWith(AttachmentName, comparisonType: StringComparison.OrdinalIgnoreCase);
    }

    // Two attachment names that differ only in case, held in memory so every host lists both.
    private sealed class CaseTwinFiles(IFileSystem inner) : DelegatingFileSystem(inner), IFileSystem
    {
        private readonly Dictionary<string, (byte[] Bytes, DateTime Modified)> _twins = [];

        public List<string> Opened { get; } = [];

        public void Add(string name, byte[] bytes, DateTime modified) => _twins[name] = (bytes, modified);

        public override Stream Open(string path, FileOpenMode mode)
        {
            string? name = TwinName(path);
            if (name is null)
            {
                return base.Open(path, mode: mode);
            }

            Opened.Add(name);
            return new MemoryStream(_twins[name].Bytes, writable: false);
        }

        IEnumerable<RtlFileEntry> IFileSystem.Enumerate(string directory)
        {
            foreach (RtlFileEntry entry in Inner.Enumerate(directory))
            {
                yield return entry;
            }

            if (!IsAttachment(directory))
            {
                yield break;
            }

            foreach ((string name, (byte[] bytes, DateTime modified)) in _twins)
            {
                yield return new RtlFileEntry(name, Size: bytes.Length, Attribute: 0, Modified: modified);
            }
        }

        DateTime? IFileSystem.LastWriteTime(string path)
        {
            string? name = TwinName(path);
            return name is null ? Inner.LastWriteTime(path) : _twins[name].Modified;
        }

        bool IFileSystem.FileExists(string path)
        {
            string? name = TwinName(path);
            return name is not null || Inner.FileExists(path);
        }

        private string? TwinName(string path)
        {
            foreach (string name in _twins.Keys)
            {
                if (path.EndsWith("\\" + name, comparisonType: StringComparison.Ordinal)
                    || path.EndsWith("/" + name, comparisonType: StringComparison.Ordinal)
                    || string.Equals(path, name, comparisonType: StringComparison.Ordinal))
                {
                    return name;
                }
            }

            return null;
        }

        private static bool IsAttachment(string directory)
            => directory.EndsWith("Attachments", comparisonType: StringComparison.OrdinalIgnoreCase)
                || directory.EndsWith("Attachments\\", comparisonType: StringComparison.OrdinalIgnoreCase)
                || directory.EndsWith("Attachments/", comparisonType: StringComparison.OrdinalIgnoreCase);
    }

    // Counts staged writes and the file name of every open, for the volume's own case rules.
    private sealed class OpenLog(IFileSystem inner) : DelegatingFileSystem(inner)
    {
        public List<string> Names { get; } = [];

        public int StagedWriteCount { get; private set; }

        public override Stream Open(string path, FileOpenMode mode)
        {
            Names.Add(Tail(path));
            if (mode == FileOpenMode.Create && path.EndsWith(StagingSuffix, comparisonType: StringComparison.OrdinalIgnoreCase))
            {
                StagedWriteCount++;
            }

            return base.Open(path, mode: mode);
        }

        private static string Tail(string path)
        {
            int slash = path.LastIndexOfAny(['\\', '/']);
            return slash < 0 ? path : path[(slash + 1)..];
        }
    }

    // The numbered open of the attachment meets a real handle that shares nothing. The handle
    // stays open while that open runs, then closes.
    private sealed class ShareLockOnOpen(IFileSystem inner, int lockedOpen) : DelegatingFileSystem(inner)
    {
        public int Opens { get; private set; }

        public override Stream Open(string path, FileOpenMode mode)
        {
            if (IsAttachment(path))
            {
                Opens++;
                if (Opens == lockedOpen)
                {
                    string lockedPath = Path.Combine(RtlHost.Files.UserDirectory!, "Attachments", AttachmentName);
                    using FileStream other = new(lockedPath, mode: FileMode.Open, access: FileAccess.Read, share: FileShare.None);
                    return base.Open(path, mode: mode);
                }
            }

            return base.Open(path, mode: mode);
        }

        private static bool IsAttachment(string path)
            => path.EndsWith(AttachmentName, comparisonType: StringComparison.OrdinalIgnoreCase)
                && path.Contains("Attachments", comparisonType: StringComparison.OrdinalIgnoreCase);
    }

    // One listed name keeps a chosen size. The file on disk stays small. The poll sees the listed size.
    private sealed class ListedSizeFiles(IFileSystem inner, string name, int listedSize) : DelegatingFileSystem(inner), IFileSystem
    {
        public List<string> Opened { get; } = [];

        public override Stream Open(string path, FileOpenMode mode)
        {
            Opened.Add(Tail(path));
            return base.Open(path, mode: mode);
        }

        IEnumerable<RtlFileEntry> IFileSystem.Enumerate(string directory)
        {
            foreach (RtlFileEntry entry in Inner.Enumerate(directory))
            {
                yield return string.Equals(entry.Name, name, comparisonType: StringComparison.Ordinal)
                    ? new RtlFileEntry(entry.Name, Size: listedSize, Attribute: entry.Attribute, Modified: entry.Modified)
                    : entry;
            }
        }

        private static string Tail(string path)
        {
            int slash = path.LastIndexOfAny(['\\', '/']);
            return slash < 0 ? path : path[(slash + 1)..];
        }
    }
}
