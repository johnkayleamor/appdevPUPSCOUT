using appdevPUPSCOUT.Services;

namespace appdevPUPSCOUT.Tests;

public class RateLimitTests
{
    [Fact]
    public void FourthSubmissionInWindowIsDenied()
    {
        var limiter = new ReportSubmissionLimiter();

        Assert.True(limiter.TryAcquire("user-1"));
        Assert.True(limiter.TryAcquire("user-1"));
        Assert.True(limiter.TryAcquire("user-1"));
        Assert.False(limiter.TryAcquire("user-1"));
    }

    [Fact]
    public void DifferentUsersHaveIndependentLimits()
    {
        var limiter = new ReportSubmissionLimiter();

        Assert.True(limiter.TryAcquire("user-1"));
        Assert.True(limiter.TryAcquire("user-1"));
        Assert.True(limiter.TryAcquire("user-1"));
        Assert.False(limiter.TryAcquire("user-1"));

        Assert.True(limiter.TryAcquire("user-2"));
    }
}
