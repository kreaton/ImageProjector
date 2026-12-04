namespace ImageProjector.Core;

/// <summary>Moving slides around in the tray, and stepping through it while projecting.</summary>
public static class TrayOrder
{
    /// <summary>
    /// Moves the items at <paramref name="indexes"/> (kept in their relative order) so they land before
    /// the item that is at <paramref name="insertAt"/> now; <c>list.Count</c> moves them to the end.
    /// Returns the new index of the first moved item.
    /// </summary>
    public static int MoveTo<T>(IList<T> list, IEnumerable<int> indexes, int insertAt)
    {
        var sorted = indexes.Where(i => i >= 0 && i < list.Count).Distinct().Order().ToList();
        if (sorted.Count == 0)
            return -1;
        insertAt = Math.Clamp(insertAt, 0, list.Count);

        var moving = sorted.Select(i => list[i]).ToList();
        // Removing items before the insertion point shifts it left.
        var target = insertAt - sorted.Count(i => i < insertAt);
        for (int k = sorted.Count - 1; k >= 0; k--)
            list.RemoveAt(sorted[k]);
        for (int k = 0; k < moving.Count; k++)
            list.Insert(target + k, moving[k]);
        return target;
    }

    /// <summary>The slide after <paramref name="current"/>, or -1 at the end unless <paramref name="loop"/>.</summary>
    public static int Next(int current, int count, bool loop)
    {
        if (count == 0) return -1;
        if (current + 1 < count) return current + 1;
        return loop ? 0 : -1;
    }

    /// <summary>The slide before <paramref name="current"/>, or -1 at the start unless <paramref name="loop"/>.</summary>
    public static int Previous(int current, int count, bool loop)
    {
        if (count == 0) return -1;
        if (current > 0) return Math.Min(current - 1, count - 1);
        return loop ? count - 1 : -1;
    }
}
