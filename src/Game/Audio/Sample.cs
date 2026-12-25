#nullable disable warnings
// Translated from Sound.pas.
using Aow.Rtl;

namespace Aow.Game.Audio;

// FDelay (Update ticks before it plays), FSampleData, FCallBack, FStatus. One playing sound
// effect, in SampleList
public class Sample : IDisposable
{
    public static SampleClass Descriptor { get; } = new("Sample", Create);

    private Action<Sample, SampleCallbackMode>? _callback;

    internal void SetCallbackHandler(Action<Sample, SampleCallbackMode>? handler) => _callback = handler;

    // Sound.pas:746
    protected internal virtual bool GetPlaying() => Delay != 0;

    // Sound.pas:81
    public virtual int Volume
    {
        get => throw AbstractErrorException.Create("Abstract Error");
        // Sound.pas:82
        set => throw AbstractErrorException.Create("Abstract Error");
    }

    // Sound.pas:83
    public virtual bool Looped
    {
        get => throw AbstractErrorException.Create("Abstract Error");
        // Sound.pas:84
        set => throw AbstractErrorException.Create("Abstract Error");
    }

    // Sound.pas:85
    public virtual SamplePanning Panning
    {
        get => throw AbstractErrorException.Create("Abstract Error");
        // Sound.pas:86
        set => throw AbstractErrorException.Create("Abstract Error");
    }

    // Sound.pas:761
    // { Called every tick (ProcessSound): a delayed sample counts down and plays, a finished one that
    //   does not loop destroys itself. }
    public virtual void Update()
    {
        if (Status.Contains(Statuses.Running) && !GetPlaying())
        {
            if (Delay != 0)
            {
                Delay -= 1;
                if (Delay == 0)
                {
                    Play();
                }
            }
            else
            {
                if (!Looped)
                {
                    Dispose();
                }
            }
        }
    }

    // Sound.pas:727
    protected Sample(ConstructionContext context, SampleData sampleData)
    {
        context.Capture(this);
        _ = AudioHost.SampleList.Add(this);
        SampleData = sampleData;
        SampleData.AddRef();
    }

    // Sound.pas:751
    public virtual void Play()
    {
    }

    // Sound.pas:755
    public virtual void Stop()
    {
    }

    // Sound.pas:735
    public virtual void Dispose()
    {
        // ProcessSound asks every sample of the list again, so the sample leaves it even when its callback throws.
        TeardownSequence teardown = new();
        teardown.Step("sample callback", step: () => _callback?.Invoke(this, SampleCallbackMode.Done));
        teardown.Step("sample data", step: () => SampleData?.Release());
        SampleData = null;
        _ = AudioHost.SampleList?.Remove(this);
        teardown.Finish();
    }

    // Sound.pas:774
    public void Execute()
    {
        if (!Status.Contains(Statuses.Running))
        {
            if (Delay == 0)
            {
                Play();
            }

            Status |= Statuses.Running;
        }
    }

    public SampleData? SampleData { get; private set; }
    public int Delay { get; set; }
    public Statuses Status { get; private set; }
    public bool Playing => GetPlaying();

    // Sound.pas:89
    public static Sample Create(SampleData data)
        => ConstructionContext.Create(data, static (context, sampleData) => new Sample(context, sampleData: sampleData));

    [Flags]
    public enum Statuses : byte
    {
        None = 0,
        Running = 1 << 0,
    }
}
