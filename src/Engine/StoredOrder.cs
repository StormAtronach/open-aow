namespace Aow.Engine;

/// <summary>
/// Reorders a live list so the stored ids come first. An id the live list does not hold is
/// skipped. A live id the stored list omits stays after the stored ids, in the order the live
/// list already had.
/// </summary>
public static class StoredOrder
{
    public static void MoveToFront(int count, Func<int, int> idAt, Action<int, int> move, int[] storedIds)
    {
        int place = 0;
        foreach (int id in storedIds)
        {
            int found = -1;
            for (int index = place; index < count; index++)
            {
                if (idAt(index) == id)
                {
                    found = index;
                    break;
                }
            }

            if (found < 0)
            {
                continue;
            }

            if (found != place)
            {
                move(found, place);
            }

            place++;
        }
    }
}
