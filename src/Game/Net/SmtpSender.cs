// Translated from AoWSMTPDlg.pas.
using Aow.Rtl;

namespace Aow.Game.Net;

// Declaration-only field type from ims.dpl. The port has no mail service yet (design.md open
// question 7), so this stand-in keeps the component's settings and fails every send.
public sealed partial class SmtpSender(Component owner) : Component(owner)
{
    /// <summary>
    /// What the player is told in place of a send by SMTP, as MultiWindow tells of network
    /// play (platform.md section 9).
    /// </summary>
    public const string NotAvailableText = "Sending games by e-mail (SMTP) is not available in this version.";

    public string Host { get; set; } = "";
    // The layout of the dialog sets it.
    public MailMessage Message { get; set; } = null!;

    // AoWSMTPDlg.pas:29, TagSocket.SetWinsockLoaded. .NET sockets need no Winsock loading, so the
    // setting does nothing.
    public bool WinsockLoaded
    {
        set { }
    }

    // AoWSMTPDlg.pas:30
    public void Send() => throw new NotSupportedException(NotAvailableText);
}
