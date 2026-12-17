namespace DecompDiff.App.ViewModels;

internal static class TreeExpansion
{
    public static void ExpandOne<T>(
        IEnumerable<T> roots,
        Func<T, IReadOnlyList<T>> children,
        Func<T, bool> isExpanded,
        Action<T, bool> setExpanded)
    {
        var target = -1;
        Each(roots, children, isExpanded, 0, true, (depth, open, count) =>
        {
            if (count > 0 && !open && (target < 0 || depth < target))
            {
                target = depth;
            }
        });
        if (target < 0)
        {
            return;
        }

        Each(roots, children, isExpanded, 0, true, (node, depth, open, count) =>
        {
            if (depth == target && count > 0 && !open)
            {
                setExpanded(node, true);
            }
        });
    }

    public static void CollapseOne<T>(
        IEnumerable<T> roots,
        Func<T, IReadOnlyList<T>> children,
        Func<T, bool> isExpanded,
        Action<T, bool> setExpanded)
    {
        var target = -1;
        Each(roots, children, isExpanded, 0, true, (depth, open, count) =>
        {
            if (count > 0 && open && depth > target)
            {
                target = depth;
            }
        });
        if (target < 0)
        {
            return;
        }

        Each(roots, children, isExpanded, 0, true, (node, depth, open, count) =>
        {
            if (depth == target && count > 0 && open)
            {
                setExpanded(node, false);
            }
        });
    }

    private static void Each<T>(
        IEnumerable<T> nodes,
        Func<T, IReadOnlyList<T>> children,
        Func<T, bool> isExpanded,
        int depth,
        bool visible,
        Action<int, bool, int> seen)
    {
        foreach (var node in nodes)
        {
            var kids = children(node);
            var open = isExpanded(node);
            if (visible)
            {
                seen(depth, open, kids.Count);
            }

            Each(kids, children, isExpanded, depth + 1, visible && open, seen);
        }
    }

    private static void Each<T>(
        IEnumerable<T> nodes,
        Func<T, IReadOnlyList<T>> children,
        Func<T, bool> isExpanded,
        int depth,
        bool visible,
        Action<T, int, bool, int> change)
    {
        foreach (var node in nodes)
        {
            var kids = children(node);
            var open = isExpanded(node);
            if (visible)
            {
                change(node, depth, open, kids.Count);
                open = isExpanded(node);
            }

            Each(kids, children, isExpanded, depth + 1, visible && open, change);
        }
    }
}
