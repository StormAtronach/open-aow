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

    // A refused delete skips the attachment at its stamp. A changed file at the same name
    // stages on the next poll, with no ResetSearch in between.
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

        Assert.Equal(2, files.StagedWriteCount);
        Assert.True(File.Exists(check.Attachment));
        Assert.Empty(check.EmailInFiles());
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

        public override Stream Open(string path, FileOpenMode mode)
        {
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
}
