using System.Globalization;
using Aow.Game.Events;
using Aow.Game.UI.Dialogs;
using Aow.Platform;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 577: the Check E-mail dialog (TPOP3Dlg, AoWPOP3Dlg.pas) and the send dialog of an
/// automated send (TSMTPDlg, AoWSMTPDlg.pas). The Check E-mail dialog checks the attachment
/// folder on its 5th update and every 151 updates after. That folder lies inside the user
/// directory, and any other setting gets one message that names the user directory. The send
/// dialog has no mail service to send with, says so, and hands its event back to the game when it
/// closes. These cases run on every platform the suite runs on. The moves of real turn files need
/// the installed game and are in PbemCheckEmailTests.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class PbemDialogTests : IDisposable
{
    // The text of SmtpSender.NotAvailableText, written out so this test also builds on the tree before issue 577.
    private const string SmtpNotAvailableText = "Sending games by e-mail (SMTP) is not available in this version.";

    // The text of Pop3Dialog.AttachmentFolderFormat, written out for the same reason.
    private const string AttachmentFolderFormat = "Check E-mail reads turn files only from a folder inside the user directory {0}. In the e-mail settings, set the attachment directory to a folder there, for example Attachments, and let your mail program save turn attachments into that folder.";

    private readonly DirectoryInfo _user = Directory.CreateTempSubdirectory("openaow-pbem-user-");

    private readonly DirectoryInfo _outside = Directory.CreateTempSubdirectory("openaow-pbem-outside-");

    private readonly string _attachmentDirectory = EngineFixture.Engine.Registry.GetAttachmentDirectory();

    private readonly List<string> _messages = [];

    private readonly List<string> _links = [];

    // The engine's startup directory is the fixture root, so the game root of the layered service
    // is that root, and the user directory is a separate temporary folder, as in the desktop host.
    // EngineState installs the fixture's services before each case, so each case installs these
    // after it.
    private void Install()
    {
        RtlHost.Files = new LayeredFileSystem(EngineFixture.Root, userDirectory: _user.FullName);
        LegacyApplication.MessageHandler = _messages.Add;
    }

    public void Dispose()
    {
        EngineFixture.Engine.Registry.SetAttachmentDirectory(_attachmentDirectory);
        bool linksGone = true;
        foreach (string link in _links.AsEnumerable().Reverse())
        {
            linksGone &= DirectoryLinks.Remove(link);
        }

        if (linksGone && !DirectoryLinks.IsLink(_user.FullName))
        {
            _user.Delete(recursive: true);
        }

        if (!DirectoryLinks.IsLink(_outside.FullName))
        {
            _outside.Delete(recursive: true);
        }
    }

    private string UserPath(params string[] parts) => Path.Combine([_user.FullName, .. parts]);

    // The two forms platform.md section 9 documents: relative to the user directory, and the host
    // path the file manager shows. Each runs with the folder missing and with it empty.
    [Theory]
    [InlineData("relative", false)]
    [InlineData("relative", true)]
    [InlineData("host", false)]
    [InlineData("host", true)]
    public void AFolderInsideTheUserDirectoryIsCheckedWithoutAMessage(string form, bool exists)
    {
        Install();
        if (exists)
        {
            _ = Directory.CreateDirectory(UserPath("Attachments"));
        }

        EngineFixture.Engine.Registry.SetAttachmentDirectory(form == "relative" ? "Attachments" : UserPath("Attachments"));
        using Component owner = new(null);
        Pop3Dialog dialog = Pop3(owner);
        dialog.ShowDialog();
        RunPastBothChecks(dialog);

        Assert.Empty(_messages);
        Assert.Equal(0, dialog.CheckAttachments());
        Assert.Equal(0, dialog.FoundEmailGamesList.Items.Count);
        // The label names the folder where the player finds it.
        Assert.Contains(UserPath("Attachments"), dialog.AttachmentDirectoryLabel.Text, comparisonType: StringComparison.OrdinalIgnoreCase);
    }

    // No setting, a host folder outside the user directory, a path that climbs out of it, another
    // drive on Windows (the root folder on Linux and macOS), and a name the file service refuses.
    // Each gets one message per opening of the dialog, and the checks count 0.
    [Theory]
    [InlineData("none")]
    [InlineData("outside")]
    [InlineData("climbs out")]
    [InlineData("other root")]
    [InlineData("refused")]
    public void AnyOtherFolderGetsOneMessageThatNamesTheUserDirectory(string setting)
    {
        Install();
        _ = Directory.CreateDirectory(Path.Combine(_outside.FullName, "Mail"));
        File.WriteAllText(Path.Combine(_outside.FullName, "Mail", "turn.asg"), contents: "not read");
        string value = setting switch
        {
            "none" => "",
            "outside" => Path.Combine(_outside.FullName, "Mail"),
            "climbs out" => Path.Combine("..", _outside.Name, "Mail"),
            "other root" => OtherRoot(),
            "refused" => "Mail:Box",
            _ => throw new ArgumentOutOfRangeException(nameof(setting)),
        };
        EngineFixture.Engine.Registry.SetAttachmentDirectory(value);
        using Component owner = new(null);
        Pop3Dialog dialog = Pop3(owner);

        dialog.ShowDialog();
        RunPastBothChecks(dialog);

        Assert.Equal([string.Format(CultureInfo.InvariantCulture, format: AttachmentFolderFormat, arg0: _user.FullName)], _messages);
        Assert.Equal(0, dialog.CheckAttachments());
        Assert.Equal(0, dialog.FoundEmailGamesList.Items.Count);
        Assert.True(File.Exists(Path.Combine(_outside.FullName, "Mail", "turn.asg")));
        _ = Assert.Single(_messages);

        // A second opening says it once more.
        dialog.ShowDialog();
        Assert.Equal(2, _messages.Count);
    }

    // The attachment folder is a link to a download folder. The layer refuses the link, so the
    // dialog says so and the check counts 0. The turn file stays in the download folder.
    [SkippableTheory]
    [InlineData("relative")]
    [InlineData("host")]
    public void AnAttachmentFolderThatIsALinkGetsTheMessageAndCountsZero(string form)
    {
        Install();
        string downloads = Path.Combine(_outside.FullName, "Downloads");
        _ = Directory.CreateDirectory(downloads);
        string turn = Path.Combine(downloads, "turn.asg");
        File.WriteAllText(turn, contents: "not moved");
        string link = UserPath("Attachments");
        bool created = DirectoryLinks.TryCreate(link, target: downloads);
        if (DirectoryLinks.IsLink(link))
        {
            _links.Add(link);
        }

        Skip.If(!created, reason: DirectoryLinks.SkipReason);
        EngineFixture.Engine.Registry.SetAttachmentDirectory(form == "relative" ? "Attachments" : link);
        using Component owner = new(null);
        Pop3Dialog dialog = Pop3(owner);

        dialog.ShowDialog();

        Assert.Equal([string.Format(CultureInfo.InvariantCulture, format: AttachmentFolderFormat, arg0: _user.FullName)], _messages);
        Assert.Equal(0, dialog.CheckAttachments());
        Assert.Equal(0, dialog.FoundEmailGamesList.Items.Count);
        Assert.True(File.Exists(turn));
        Assert.False(Directory.Exists(UserPath("EmailIn")));
    }

    // The scan reaches the file and opens it. The validation refuses a file that is no turn file.
    // The file stays, and no staged copy is written. The next poll does not open it.
    [Fact]
    public void CheckEmailScansAndRefusesAFileThatIsNoTurnFile()
    {
        Install();
        _ = Directory.CreateDirectory(UserPath("Attachments", "folder.asg"));
        string stranger = UserPath("Attachments", "stranger.asg");
        File.WriteAllText(stranger, contents: "not a turn file");
        EngineFixture.Engine.Registry.SetAttachmentDirectory("Attachments");
        RecordingFiles files = new(RtlHost.Files);
        RtlHost.Files = files;
        using Component owner = new(null);
        Pop3Dialog dialog = Pop3(owner);

        Assert.Equal(0, dialog.CheckAttachments());

        Assert.Contains(files.Opened, name => name.EndsWith("stranger.asg", comparisonType: StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(files.Opened, name => name.Contains("openaow-incoming", comparisonType: StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(files.Opened, name => name.Contains("folder.asg", comparisonType: StringComparison.OrdinalIgnoreCase));
        Assert.True(File.Exists(stranger));
        Assert.False(File.Exists(UserPath("EmailIn", "stranger.asg.openaow-incoming")));
        Assert.Equal(0, dialog.FoundEmailGamesList.Items.Count);

        int opened = files.Opened.Count;
        Assert.Equal(0, dialog.CheckAttachments());
        Assert.Equal(opened, files.Opened.Count);
    }

    [Fact]
    public void AnAutomatedSendSaysSmtpIsMissingAndHandsTheFailedEventBack()
    {
        Install();
        using Component owner = new(null);
        UIContext ui = new(EngineFixture.Engine);
        SmtpDialog dialog = new(ui);
        DialogControls.Fill(dialog, owner: owner);
        SmtpEventLog log = new(null, holder: EngineFixture.Engine);
        List<EventLog?> done = [];

        SmtpDialog.ShowSmtpEvent(dialog, eventValue: log, done: done.Add);
        dialog.DlgUpdate();

        Assert.Equal([SmtpNotAvailableText], _messages);
        Assert.True(dialog.Window.Visible);
        Assert.True(dialog.FailedPanel.Visible);
        Assert.False(dialog.SendPanel.Visible);
        Assert.Empty(done);

        // Abort hides the dialog, and the hide finishes it (AoWSMTPDlg.pas:161).
        dialog.ExitBtnClick();
        dialog.DlgHide();

        Assert.False(dialog.Window.Visible);
        Assert.Same(log, Assert.Single(done));
        Assert.False(log.Success);
        dialog.DlgHide();
        _ = Assert.Single(done);
    }

    // On Windows a folder on another drive than the user directory's. Linux and macOS have no
    // drives, and the matching case there is a folder at the root of the file system.
    private string OtherRoot()
    {
        string root = Path.GetPathRoot(_user.FullName)!;
        if (!OperatingSystem.IsWindows())
        {
            return Path.Join(root, "Mail");
        }

        char letter = char.ToUpperInvariant(root[0]) == 'Z' ? 'Y' : 'Z';
        return Path.Join($"{letter}{Path.VolumeSeparatorChar}{Path.DirectorySeparatorChar}", "Mail");
    }

    // The 5th update checks, then the delay restarts at 150 on the 31st and the 156th checks again.
    private static void RunPastBothChecks(Pop3Dialog dialog)
    {
        dialog.ResetSearch();
        for (int update = 1; update <= 160; update++)
        {
            dialog.DlgUpdate();
        }
    }

    private static Pop3Dialog Pop3(Component owner)
    {
        UIContext ui = new(EngineFixture.Engine);
        Pop3Dialog dialog = new(ui);
        DialogControls.Fill(dialog, owner: owner);
        return dialog;
    }

    private sealed class RecordingFiles(IFileSystem inner) : DelegatingFileSystem(inner)
    {
        public List<string> Opened { get; } = [];

        public override Stream Open(string path, FileOpenMode mode)
        {
            Opened.Add(path);
            return base.Open(path, mode: mode);
        }
    }
}
