namespace Aow.Platform.Import;

/// <summary>An import that did not succeed. The message is text for the player.</summary>
public sealed class GameImportException(string message, Exception? innerException = null) : Exception(message, innerException);
