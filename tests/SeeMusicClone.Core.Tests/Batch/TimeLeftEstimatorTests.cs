using SeeMusicClone.Core.Batch;

namespace SeeMusicClone.Core.Tests.Batch;

public sealed class TimeLeftEstimatorTests
{
    [Fact]
    public void Report_ReturnsNullUntilThereIsEnoughProgress()
    {
        var estimator = new TimeLeftEstimator();

        Assert.Null(estimator.Report(0.05, 4.0));
        Assert.Null(estimator.Report(0.06, 4.5)); // only 1% more work
        Assert.Null(estimator.Report(0.10, 4.8)); // under a second since the first report
    }

    [Fact]
    public void Report_IgnoresSetupTimeBeforeTheFirstReport()
    {
        var estimator = new TimeLeftEstimator();

        // 10 s of model loading, then 10% of the work every 4 s.
        estimator.Report(0.10, 10.0);
        var left = estimator.Report(0.30, 18.0);

        Assert.NotNull(left);
        Assert.Equal(28.0, left!.Value, 6); // 70% left at 4 s per 10%
    }

    [Fact]
    public void Report_ReturnsZeroWhenDone()
    {
        var estimator = new TimeLeftEstimator();

        Assert.Equal(0, estimator.Report(1.0, 3.0));
    }
}
