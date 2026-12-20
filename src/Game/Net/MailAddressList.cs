// Translated from E3IMSTypes.pas.

namespace Aow.Game.Net;

/// <summary>A recipient of a mail message: the address and the display name.</summary>
public readonly record struct MailAddress(string Address, string Name);

// The recipients of a mail message, kept as data. The original's TmsAddressList lives in ims.dpl.
public sealed class MailAddressList
{
    private readonly List<MailAddress> _addresses = [];

    public IReadOnlyList<MailAddress> Addresses => _addresses;

    // E3IMSTypes.pas:19
    public void Clear() => _addresses.Clear();

    // E3IMSTypes.pas:20
    public void AddAddress(string address, string name) => _addresses.Add(new MailAddress(address, Name: name));
}
