namespace Aow.Game.Audio;

/// <summary>Sound that is written while it plays, such as the sound of a film. It plays from the first
/// write on. The end of the stream is silent until more sound is written. Disposing it stops the sound.</summary>
public interface ISoundStream : IDisposable
{
    /// <summary>How many bytes fit in now.</summary>
    int FreeLength { get; }

    /// <summary>What the player hears now, in milliseconds from the start of the sound. The output takes
    /// sound in blocks, so the exact position lies between two values. Before the first sound arrives at
    /// the output both are negative or zero.</summary>
    (double Earliest, double Latest) HeardPosition { get; }

    /// <summary>True when no more sound comes and the output took all of it.</summary>
    bool IsFinished { get; }

    /// <summary>Appends whole sample frames, at most <see cref="FreeLength"/> bytes.</summary>
    void Write(ReadOnlySpan<byte> data);

    /// <summary>Says that the last sound is written.</summary>
    void Complete();
}
