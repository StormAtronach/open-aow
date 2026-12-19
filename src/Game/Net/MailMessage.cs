#nullable disable warnings
// Translated from AoWSMTPDlg.pas.
using Aow.Rtl;

namespace Aow.Game.Net;

// declarations of AoWSMTPDlg, from AoW.exe
// Declaration-only field type from ims.dpl. The port keeps the message as data.
public sealed partial class MailMessage(Component owner) : Component(owner)
{
    public MailHeader Header { get; } = new();
    public string Subject { get; set; } = "";
    public bool IncludeHeader { get; set; }
    public bool Encode { get; set; }
    public MailAttachmentList Attachments { get; } = new();
    public MailAddressList Recipients { get; } = new();
    public IReadOnlyList<string> Body { get; private set; } = [];

    // AoWSMTPDlg.pas:20
    public void SetBody(DelphiStringCollection value) => Body = [.. value];
}
