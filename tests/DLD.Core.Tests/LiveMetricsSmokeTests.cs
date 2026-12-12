using DLD.Core.Native;
using Xunit;

namespace DLD.Core.Tests;

public sealed class LiveMetricsSmokeTests
{
    [Fact]
    public void LiveMetricsProvider_SamplesDiskActivityAndSpaceWithoutAdmin()
    {
        using var provider = new LiveMetricsProvider();
        Thread.Sleep(150);

        var activity = provider.SampleDiskActivePercent();
        var spaces = LiveMetricsProvider.QueryDiskFreeSpaceByPhysicalIndex();

        Assert.NotEmpty(activity);
        Assert.All(activity.Values, v => Assert.InRange(v, 0.0, 100.0));
        Assert.NotEmpty(spaces);
        Assert.Contains(spaces.Values, s => s.TotalBytes > 0 && s.DriveLetters.Count > 0);
    }
}
