namespace OkulTorenStudio.Core.Models;

public readonly record struct TabSpan(double Left, double Width);

public static class TabDragGeometry
{
    public static int ComputeReorderTargetIndex(
        double pointerX,
        IReadOnlyList<TabSpan> tabSpans,
        int currentIndex,
        int pinnedPrefixCount = 1)
    {
        if (tabSpans is null || tabSpans.Count == 0)
            return 0;

        int safePinned = Math.Clamp(pinnedPrefixCount, 0, tabSpans.Count);
        if (tabSpans.Count <= safePinned)
            return Math.Clamp(currentIndex, 0, tabSpans.Count - 1);

        int result = tabSpans.Count - 1;
        for (int i = safePinned; i < tabSpans.Count; i++)
        {
            double midpoint = tabSpans[i].Left + tabSpans[i].Width * 0.5;
            if (pointerX < midpoint)
            {
                result = i;
                break;
            }
        }

        return Math.Clamp(result, safePinned, tabSpans.Count - 1);
    }

    public static bool ShouldTearOff(
        double startY,
        double currentY,
        double verticalThreshold = 48.0,
        bool isOutsideWindowBounds = false)
    {
        return isOutsideWindowBounds || Math.Abs(currentY - startY) >= verticalThreshold;
    }

    public static bool IsInDockZone(
        int screenX,
        int screenY,
        int zoneLeft,
        int zoneTop,
        int zoneWidth,
        int zoneHeight)
    {
        if (zoneWidth <= 0 || zoneHeight <= 0)
            return false;

        return screenX >= zoneLeft
               && screenX <= zoneLeft + zoneWidth
               && screenY >= zoneTop
               && screenY <= zoneTop + zoneHeight;
    }

    public static (int X, int Y) ClampWindowPosition(
        int desiredX,
        int desiredY,
        int windowWidth,
        int windowHeight,
        int workLeft,
        int workTop,
        int workWidth,
        int workHeight)
    {
        if (workWidth <= 0 || workHeight <= 0)
            return (desiredX, desiredY);

        int maxX = Math.Max(workLeft, workLeft + workWidth - windowWidth);
        int maxY = Math.Max(workTop, workTop + workHeight - windowHeight);
        int x = Math.Clamp(desiredX, workLeft, maxX);
        int y = Math.Clamp(desiredY, workTop, maxY);
        return (x, y);
    }
}
