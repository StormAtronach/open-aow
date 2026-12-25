namespace Aow.Platform.Import;

/// <summary>One file that an archive holds, under its path in the game folder with '/' between the parts.</summary>
internal sealed class GameArchiveFile(string path, long length, Action<Stream> copyTo)
{
    public string Path { get; } = path;

    public long Length { get; } = length;

    public void CopyTo(Stream target) => copyTo(target);
}
