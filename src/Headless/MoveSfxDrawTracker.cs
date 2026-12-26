namespace Aow.Headless;

/// <summary>
/// Tracks move-sound opportunity frames and post-reseed drawn plays during token recording and
/// segment replay (issue 343, step 3). Keying rows by 0-based <c>traceLine</c> separates derived
/// events that share token counter <c>-1</c>.
/// </summary>
internal sealed class MoveSfxDrawTracker
{
    private readonly List<PostReseedDraw> _postReseedDraws = [];
    private readonly List<Opportunity> _opportunities = [];

    public void RecordOpportunity(
        int traceLine,
        int counter,
        int executeCount,
        int seatedPlayerNumber,
        int viewHexX,
        int viewHexY,
        int viewWidthHex,
        int viewHeightHex,
        int viewMapLevel)
    {
        _opportunities.Add(new Opportunity(
            traceLine: traceLine,
            counter: counter,
            executeCount: executeCount,
            seatedPlayerNumber: seatedPlayerNumber,
            viewHexX: viewHexX,
            viewHexY: viewHexY,
            viewWidthHex: viewWidthHex,
            viewHeightHex: viewHeightHex,
            viewMapLevel: viewMapLevel));
    }

    public void RecordPlay(int traceLine, int counter, int executeCount, int sfxIndex, int childCount)
    {
        if (childCount <= 0)
        {
            return;
        }

        _postReseedDraws.Add(new PostReseedDraw(
            traceLine: traceLine,
            counter: counter,
            executeCount: executeCount,
            sfxIndex: sfxIndex,
            childCount: childCount));
    }

    /// <summary>
    /// Drops prior move-sound draws for the currently executing event when the seed of the game generator
    /// is assigned mid-event. This assumes explicit reseeds that wipe move-sound draws run inside
    /// their executing event, so keying on <c>(traceLine, counter)</c> targets only that active
    /// event and leaves completed trace lines intact.
    /// </summary>
    public void OnSeedAssigned(int traceLine, int counter)
    {
        while (_postReseedDraws.Count > 0)
        {
            PostReseedDraw tail = _postReseedDraws[^1];
            if (tail.TraceLine != traceLine || tail.Counter != counter)
            {
                break;
            }

            _postReseedDraws.RemoveAt(_postReseedDraws.Count - 1);
        }
    }

    public int[][] ExportPostReseedDraws()
    {
        int[][] result = new int[_postReseedDraws.Count][];
        for (int i = 0; i < _postReseedDraws.Count; i++)
        {
            PostReseedDraw draw = _postReseedDraws[i];
            result[i] = [draw.TraceLine, draw.Counter, draw.ExecuteCount, draw.SfxIndex, draw.ChildCount];
        }

        return result;
    }

    public int[][] ExportOpportunities()
    {
        int[][] result = new int[_opportunities.Count][];
        for (int i = 0; i < _opportunities.Count; i++)
        {
            Opportunity opportunity = _opportunities[i];
            result[i] =
            [
                opportunity.TraceLine,
                opportunity.Counter,
                opportunity.ExecuteCount,
                opportunity.SeatedPlayer,
                opportunity.ViewHexX,
                opportunity.ViewHexY,
                opportunity.ViewWidthHex,
                opportunity.ViewHeightHex,
                opportunity.ViewMapLevel,
            ];
        }

        return result;
    }

    private readonly struct PostReseedDraw(int traceLine, int counter, int executeCount, int sfxIndex, int childCount)
    {
        public int TraceLine { get; } = traceLine;

        public int Counter { get; } = counter;

        public int ExecuteCount { get; } = executeCount;

        public int SfxIndex { get; } = sfxIndex;

        public int ChildCount { get; } = childCount;
    }

    private readonly struct Opportunity(
        int traceLine,
        int counter,
        int executeCount,
        int seatedPlayerNumber,
        int viewHexX,
        int viewHexY,
        int viewWidthHex,
        int viewHeightHex,
        int viewMapLevel)
    {
        public int TraceLine { get; } = traceLine;

        public int Counter { get; } = counter;

        public int ExecuteCount { get; } = executeCount;

        public int SeatedPlayer { get; } = seatedPlayerNumber;

        public int ViewHexX { get; } = viewHexX;

        public int ViewHexY { get; } = viewHexY;

        public int ViewWidthHex { get; } = viewWidthHex;

        public int ViewHeightHex { get; } = viewHeightHex;

        public int ViewMapLevel { get; } = viewMapLevel;
    }
}
