using OkulTorenStudio.Core.Models;
using Xunit;

namespace OkulTorenStudio.Tests;

public class TabDragGeometryTests
{
    private static readonly TabSpan[] SampleTabs =
    {
        new(0, 100),   // 0: Ana Menü (pinned)
        new(104, 140), // 1: Tasarım 1 (midpoint 174)
        new(248, 160), // 2: Ders Programı (midpoint 328)
        new(412, 120), // 3: Nöbet (midpoint 472)
    };

    [Fact]
    public void ComputeReorderTargetIndex_NeverMovesBeforePinnedHomeTab()
    {
        Assert.Equal(1, TabDragGeometry.ComputeReorderTargetIndex(-50, SampleTabs, currentIndex: 2, pinnedPrefixCount: 1));
        Assert.Equal(1, TabDragGeometry.ComputeReorderTargetIndex(0, SampleTabs, currentIndex: 2, pinnedPrefixCount: 1));
        Assert.Equal(1, TabDragGeometry.ComputeReorderTargetIndex(50, SampleTabs, currentIndex: 2, pinnedPrefixCount: 1));
        Assert.Equal(1, TabDragGeometry.ComputeReorderTargetIndex(120, SampleTabs, currentIndex: 3, pinnedPrefixCount: 1));
    }

    [Fact]
    public void ComputeReorderTargetIndex_ReturnsExpectedIndexAcrossTabMidpoints()
    {
        Assert.Equal(1, TabDragGeometry.ComputeReorderTargetIndex(173.9, SampleTabs, currentIndex: 3));
        Assert.Equal(2, TabDragGeometry.ComputeReorderTargetIndex(174.0, SampleTabs, currentIndex: 1));
        Assert.Equal(2, TabDragGeometry.ComputeReorderTargetIndex(327.9, SampleTabs, currentIndex: 1));
        Assert.Equal(3, TabDragGeometry.ComputeReorderTargetIndex(328.0, SampleTabs, currentIndex: 1));
        Assert.Equal(3, TabDragGeometry.ComputeReorderTargetIndex(471.9, SampleTabs, currentIndex: 1));
        Assert.Equal(3, TabDragGeometry.ComputeReorderTargetIndex(999.0, SampleTabs, currentIndex: 1));
    }

    [Fact]
    public void ComputeReorderTargetIndex_HandlesEmptyAndOnlyPinnedTabs()
    {
        Assert.Equal(0, TabDragGeometry.ComputeReorderTargetIndex(50, Array.Empty<TabSpan>(), currentIndex: 0));
        var onlyPinned = new[] { new TabSpan(0, 100) };
        Assert.Equal(0, TabDragGeometry.ComputeReorderTargetIndex(200, onlyPinned, currentIndex: 0, pinnedPrefixCount: 1));
    }

    [Fact]
    public void ShouldTearOff_TriggersWhenVerticalThresholdExceededOrOutsideWindow()
    {
        Assert.False(TabDragGeometry.ShouldTearOff(100, 120, verticalThreshold: 48, isOutsideWindowBounds: false));
        Assert.False(TabDragGeometry.ShouldTearOff(100, 52.1, verticalThreshold: 48, isOutsideWindowBounds: false));
        Assert.True(TabDragGeometry.ShouldTearOff(100, 148, verticalThreshold: 48, isOutsideWindowBounds: false));
        Assert.True(TabDragGeometry.ShouldTearOff(100, 52, verticalThreshold: 48, isOutsideWindowBounds: false));
        Assert.True(TabDragGeometry.ShouldTearOff(100, 100, verticalThreshold: 48, isOutsideWindowBounds: true));
    }

    [Fact]
    public void IsInDockZone_DetectsInsideBoundaryAndRejectsOutsideOrEmpty()
    {
        Assert.True(TabDragGeometry.IsInDockZone(200, 100, 100, 50, 400, 110));
        Assert.True(TabDragGeometry.IsInDockZone(100, 50, 100, 50, 400, 110));
        Assert.True(TabDragGeometry.IsInDockZone(500, 160, 100, 50, 400, 110));
        Assert.False(TabDragGeometry.IsInDockZone(99, 100, 100, 50, 400, 110));
        Assert.False(TabDragGeometry.IsInDockZone(501, 100, 100, 50, 400, 110));
        Assert.False(TabDragGeometry.IsInDockZone(200, 161, 100, 50, 400, 110));
        Assert.False(TabDragGeometry.IsInDockZone(200, 100, 100, 50, 0, 110));
        Assert.False(TabDragGeometry.IsInDockZone(200, 100, 100, 50, 400, -10));
    }

    [Fact]
    public void ClampWindowPosition_HandlesPrimaryAndNegativeMultiMonitorCoordinates()
    {
        // Primary monitor 1920x1040 starting at (0, 0)
        Assert.Equal((100, 80), TabDragGeometry.ClampWindowPosition(100, 80, 1360, 840, 0, 0, 1920, 1040));
        Assert.Equal((560, 200), TabDragGeometry.ClampWindowPosition(900, 500, 1360, 840, 0, 0, 1920, 1040));
        Assert.Equal((0, 0), TabDragGeometry.ClampWindowPosition(-40, -25, 1360, 840, 0, 0, 1920, 1040));

        // Secondary monitor to the left: (-1920, -100) size 1920x1040
        Assert.Equal((-1920, -100), TabDragGeometry.ClampWindowPosition(-2200, -300, 1360, 840, -1920, -100, 1920, 1040));
        Assert.Equal((-1360, 100), TabDragGeometry.ClampWindowPosition(-1200, 100, 1360, 840, -1920, -100, 1920, 1040));
        Assert.Equal((-1500, 100), TabDragGeometry.ClampWindowPosition(-1500, 500, 1360, 840, -1920, -100, 1920, 1040));

        // Window larger than working area anchors to top-left of working area
        Assert.Equal((10, 20), TabDragGeometry.ClampWindowPosition(50, 60, 2000, 1200, 10, 20, 1280, 720));

        // Invalid working area leaves desired coordinates untouched
        Assert.Equal((12, 34), TabDragGeometry.ClampWindowPosition(12, 34, 800, 600, 0, 0, 0, 720));
    }
}
