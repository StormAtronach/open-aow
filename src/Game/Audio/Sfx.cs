#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from Sound.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

namespace Aow.Game.Audio;

// _fileName. One wave file of a sequence
public sealed class Sfx(CustomNode owner) : EngineObject(owner)
{
    public new const int ClassId = 2_162_689;

    // Sound.pas:1027
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        // The original ReadWrite leaves out the file name under text only (the translate stream).
        if (!persister.Translating())
        {
            FileName = persister.String("FileName", value: FileName);
        }
    }

    // Sound.pas:1034
    public Sample Play() => AudioPlayback.PlaySample(FileName);

    // Sound.pas:1039
    public Sample Play(int volume, bool looped, int delay, SamplePanning panning, Action<Sample, SampleCallbackMode> callback) => AudioPlayback.PlaySample(FileName, volume, looped: looped, delay, panning, callback);

    public string FileName { get; private set; } = "";

}
