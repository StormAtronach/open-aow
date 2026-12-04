#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.

using Aow.Game.Combat;

using Aow.Game.World.Movement;

namespace Aow.Game.World.Map;

public sealed partial class StrategicMap
{
    // Commits each completed field into info through the pure value Fold. The legacy try/finally
    // also wrote a mid-field partial sum on a throw, and no caller catches around this method.
    public void RetrieveBattleFieldInfo(int x, int y, int level, int radius, ref BattleFieldInfo info)
    {
        MapLevel mapLevel = MapContainer.GetMapLevel(level);
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, x, y, radius: 0);
        while (walk.Radius <= radius)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                BattleFieldStrength fieldStrength = mapLevel.GetField(walk.X, walk.Y).GetBattleFieldStrength(in info);
                info.FriendlyStrength = Math.Max(info.FriendlyStrength, info.FriendlyStrength + fieldStrength.FriendlyStrength);
                info.Strength = Math.Max(info.Strength, info.Strength + fieldStrength.Strength);
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }
    }
}
