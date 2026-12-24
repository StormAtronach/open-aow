using Aow.Game.World.Map;

namespace Aow.Game.World.Movement;

public partial class MoveControl
{
    // MoveT.PAS:1687. Resolve native field offsets through hex neighbors.
    public int CalculateTurnAroundMovePoints(ref int gapIndex)
    {
        MapCoordinate start = GapStarts[gapIndex];
        MapField rightField = MapLevel.GetField(start.X, start.Y);
        MapField leftField = rightField;
        int rightDirection = start.MapLevel, leftDirection = start.MapLevel;
        int rightPoints = 0, leftPoints = 0;
        int rightOver = rightField.CanMoveOver(this), leftOver = rightOver;
        bool isRightActive = true, isLeftActive = true, isRightFound = false, isLeftFound = false, done = false;
        int index = gapIndex;
        while (!done)
        {
            if (isRightActive)
            {
                Step(true, field: ref rightField, direction: ref rightDirection, total: ref rightPoints, over: ref rightOver, isActive: ref isRightActive, found: ref isRightFound);
            }

            if (isLeftActive)
            {
                Step(false, field: ref leftField, direction: ref leftDirection, total: ref leftPoints, over: ref leftOver, isActive: ref isLeftActive, found: ref isLeftFound);
            }
        }
        gapIndex = index;
        return isLeftFound ? leftPoints : isRightFound ? rightPoints : -1;

        void Step(bool isRight, ref MapField field, ref int direction, ref int total,
            ref int over, ref bool isActive, ref bool found)
        {
            int attempts = 0, points, nextOver;
            MapField next;
            do
            {
                next = NeighborField(field, direction);
                points = _movePoint(next, over);
                nextOver = 1;
                if (points >= 0 && (next.FieldFlags & MapField.MoveOverFlag) != 0 &&
                    (next.HexX != Destination.X || next.HexY != Destination.Y))
                {
                    nextOver = next.CanMoveOver(this);
                    if (nextOver == 0)
                    {
                        points = -1;
                    }
                }
                direction += isRight ? 1 : -1;
                if (direction > 6)
                {
                    direction = 1;
                }

                if (direction == 0)
                {
                    direction = 6;
                }

                attempts++;
            } while (points < 0 && attempts <= 6);
            direction += (isRight ? -1 : 1) * (over == 2 ? 3 : 2);
            if (direction <= 0)
            {
                direction += 6;
            }

            if (direction > 6)
            {
                direction -= 6;
            }

            over = nextOver == 2 ? 2 : 1;
            total += points;
            field = next;
            if ((isRight ? total <= MovePointsLimit : total < MovePointsLimit) && points >= 0)
            {
                int end = GapEnds.IndexOfXY(field.HexX, field.HexY);
                if (end != -1 && end >= index)
                {
                    index = end;
                    found = true;
                    done = true;
                    isActive = false;
                }
                if (field.HexX == start.X && field.HexY == start.Y)
                {
                    isActive = false;
                    if (isRight ? !isLeftActive : !isRightActive)
                    {
                        done = true;
                    }
                }
            }
            else
            {
                isActive = false;
                if (isRight ? !isLeftActive : !isRightActive)
                {
                    done = true;
                }
            }
        }
    }
}
