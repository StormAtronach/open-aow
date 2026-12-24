// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Game.World.Map;

namespace Aow.Game.World.Movement;

// inherited FChildren
public sealed class MoveSettingsList(CustomNode? owner) : OwningNode(owner), IChildList<MoveSettings>
{
    // The child in slot index, read as the original reads the list, without a range check.
    // AcceptsChild admits only a MoveSettings, so the cast never fails.
    public MoveSettings this[int index] => GetChild<MoveSettings>(index);

    protected sealed override bool AcceptsChild(EngineObject child) => child is MoveSettings;

    int IChildSink<MoveSettings>.AddChild(MoveSettings child) => AddChild(child);

    // Structur.PAS:4040
    // inherited FChildren
    public MoveSettings GetMoveSettings(int index) => this[index];

    // Structur.PAS:4045
    public int GetNoneValidMove()
    {
        int result = -1;
        int minPriority = 16_777_215;
        for (int i = GetCount() - 1; i >= 0; i--)
        {
            MoveSettings moveSettings = this[i];
            if (!moveSettings.Valid)
            {
                int priority = moveSettings.GetMovePrio();
                if (priority <= minPriority)
                {
                    result = i;
                    minPriority = priority;
                }
            }
        }

        return result;
    }

    // Structur.PAS:4064
    public int IndexOfMoveObject(object? moveObject)
    {
        int result = GetCount();
        while (result != 0)
        {
            result -= 1;
            if (moveObject == this[result].MoveObject)
            {
                return result;
            }
        }

        return -1;
    }

    // Structur.PAS:4075
    public void CalculateMovePositions(Func<MoveSettingsList, int, bool> validate)
    {
        for (int i = GetCount() - 1; i >= 0; i--)
        {
            MoveSettings settings = GetMoveSettings(i);
            settings.MovePosition = settings.Path.MovePointsToPosition(settings.MovePoints);
            settings.Valid = settings.Path.Count == 0 || settings.MovePosition == settings.Path.Count - 1;
        }

        int index = GetNoneValidMove();
        while (!(index == -1))
        {
            if (validate(this, index))
            {
                GetMoveSettings(index).Valid = true;
                for (int otherIndex = 0, last = GetCount() - 1; otherIndex <= last; otherIndex++)
                {
                    if (index != otherIndex)
                    {
                        MapCoordinate moveLocation = GetMoveSettings(index).MoveLocation;
                        MapCoordinate otherMoveLocation = GetMoveSettings(otherIndex).MoveLocation;
                        if (moveLocation == otherMoveLocation)
                        {
                            if (GetMoveSettings(index).GetMovePrio() < GetMoveSettings(otherIndex).GetMovePrio())
                            {
                                GetMoveSettings(otherIndex).Valid = false;
                            }
                        }
                    }
                }
            }
            else
            {
                MoveSettings moveSettings = GetMoveSettings(index);
                moveSettings.MovePosition += 1;
                MoveSettings moveSettings2 = GetMoveSettings(index);
                MoveSettings moveSettings3 = GetMoveSettings(index);
                GetMoveSettings(index).Valid = moveSettings2.MovePosition == moveSettings3.Path.Count - 1;
            }

            index = GetNoneValidMove();
        }
    }
}
