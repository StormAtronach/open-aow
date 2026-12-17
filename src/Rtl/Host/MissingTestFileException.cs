namespace Aow.Rtl.Host;

/// <summary>A test input file is absent. The message names the file.</summary>
public sealed class MissingTestFileException(string message) : FileNotFoundException(message);
