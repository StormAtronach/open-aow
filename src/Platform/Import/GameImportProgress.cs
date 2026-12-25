namespace Aow.Platform.Import;

/// <summary>How many bytes of the game files are written, of how many.</summary>
public readonly record struct GameImportProgress(long WrittenBytes, long TotalBytes);
