// Translated from E3IMSTypes.pas.

namespace Aow.Game.Net;

// The attached files of a mail message, kept as names. The original's TmsAttList lives in ims.dpl.
public sealed class MailAttachmentList
{
    private readonly List<string> _fileNames = [];

    public IReadOnlyList<string> FileNames => _fileNames;

    // E3IMSTypes.pas:24
    public void Clear() => _fileNames.Clear();

    // E3IMSTypes.pas:25
    public void AddFile(string fileName) => _fileNames.Add(fileName);
}
