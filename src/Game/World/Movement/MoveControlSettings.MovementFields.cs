
using Aow.Game.World.Map;

namespace Aow.Game.World.Movement;

public partial class MoveControlSettings
{
    // The test finds the points of the level that the second read takes.
    public int GetMovePoints(int x, int y, int level) => _levelData[level] is null ? 0xff_ff_ff : _levelData[level]![(y * _width) + x];
    // SetupLevel makes the points of a level before a move enters it.
    public void SetMovePoints(int x, int y, int level, int value) => _levelData[level]![(y * _width) + x] = value;

    public int GetMovePointsMapCoordinate(MapCoordinate location) => GetMovePoints(location.X, location.Y, location.MapLevel);

    public void SetMovePointsMapCoordinate(MapCoordinate location, int movePoints) => SetMovePoints(location.X, location.Y, location.MapLevel, value: movePoints);
}
