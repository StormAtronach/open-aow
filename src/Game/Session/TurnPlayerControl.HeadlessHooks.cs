using Aow.Game.Host;

using Aow.Game.World.Map;

namespace Aow.Game.Session;

public partial class TurnPlayerControl
{
    public override void NewDay()
    {
        StrategicMap map = GetEngine().StrategicMap;
        int playerNumber = PlayerIdExtensions.ToOriginal(map.SeatedPlayer);
        if (map.RequestCombatType)
        {
            map.SeatedPlayer = null;
        }

        try
        {
            base.NewDay();
        }
        finally
        {
            // A day that fails gives the seat back too. The player cannot end the turn without it (deviations.md section 271).
            if (map.RequestCombatType)
            {
                map.SeatedPlayer = PlayerId.FromOriginal((sbyte)playerNumber);
            }
        }

        GetEngine().Hooks.AfterNewDay?.Invoke(this);
    }

    private static bool HasPlayingSeat(StrategicMap strategicMap)
    {
        int turnOrderCount = strategicMap.TurnOrder.Count;
        for (int i = 0; i < turnOrderCount; i++)
        {
            sbyte candidate = (sbyte)strategicMap.TurnOrder[i];
            if (strategicMap.Players.FindPlayer(candidate) is { Status: PlayerStatus.Playing })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Completes the post-<see cref="NewDay"/> turn transition when resuming an oracle day save
    /// written inside <see cref="EngineHooks.AfterNewDay"/> (issue 343, step 3). Returns
    /// <c>Resumed = false</c> with a descriptive <c>StallReason</c> when <c>TurnOrder</c> is
    /// empty or holds no playing seat, leaving map seating untouched.
    /// </summary>
    public (bool Resumed, string? StallReason) ResumeAfterNewDay(bool isInitialDay, (int X, int Y, int Level)? viewPixel = null)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.TurnOrder.Count == 0)
        {
            string reason = isInitialDay
                ? "cannot resume day 1 after NewDay: TurnOrder is empty"
                : "cannot resume after NewDay: TurnOrder is empty";
            return (false, reason);
        }

        if (!isInitialDay && !HasPlayingSeat(strategicMap))
        {
            return (false, "cannot resume after NewDay: no Playing player in TurnOrder");
        }

        DefaultStartMap();
        if (isInitialDay)
        {
            if (!strategicMap.RequestCombatType)
            {
                // Matches StartNewMap. An empty list seats nobody. Under the switch it seats Independent.
                SeatFirstLocalHuman();
                strategicMap.ResetSeatedPlayerView();
                if (viewPixel is { } targetView)
                {
                    strategicMap.ChangeViewTo(targetView.X, targetView.Y, mapLevel: targetView.Level);
                }
            }

            int startIndex = strategicMap.TurnOrder.Count > 1 ? 1 : 0;
            NewTurn(PlayerId.FromOriginal((sbyte)strategicMap.TurnOrder[startIndex]));
            return (true, null);
        }

        if (!strategicMap.RequestCombatType)
        {
            int savedViewPixelX = viewPixel?.X ?? strategicMap.ViewPixelX;
            int savedViewPixelY = viewPixel?.Y ?? strategicMap.ViewPixelY;
            int savedViewMapLevel = viewPixel?.Level ?? strategicMap.ViewMapLevel;
            // Matches the loaded-map seat. An empty list seats nobody. Under the switch it seats Independent.
            SeatFirstLocalHuman();
            strategicMap.ChangeViewTo(savedViewPixelX, savedViewPixelY, mapLevel: savedViewMapLevel);
        }

        int index = 0;
        bool found = false;
        while (!found)
        {
            sbyte nextPlayerNumber = (sbyte)strategicMap.TurnOrder[index];
            found = strategicMap.Players.FindPlayer(nextPlayerNumber) is { Status: PlayerStatus.Playing };
            if (!found)
            {
                base.NewTurn(PlayerId.FromOriginal(nextPlayerNumber));
                base.EndTurn(PlayerId.FromOriginal(nextPlayerNumber));
                index += 1;
                if (index == strategicMap.TurnOrder.Count)
                {
                    NewDay();
                    if (strategicMap.TurnOrder.Count == 0 || !HasPlayingSeat(strategicMap))
                    {
                        return (false, "cannot resume after NewDay: no Playing player in TurnOrder after wrap");
                    }

                    index = 0;
                }
            }
        }

        NewTurn(PlayerId.FromOriginal((sbyte)strategicMap.TurnOrder[index]));
        return (true, null);
    }
}
