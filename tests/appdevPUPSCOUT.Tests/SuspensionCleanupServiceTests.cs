using appdevPUPSCOUT.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace appdevPUPSCOUT.Tests;

public class SuspensionCleanupServiceTests
{
    [Fact]
    public async Task CleanupClearsExpiredSuspensionAndKeepsActiveSuspension()
    {
        await using var db = new TestDb();
        var expired = await db.CreateUserAsync("expired@pup.edu.ph", "Student");
        var active = await db.CreateUserAsync("active@pup.edu.ph", "Student");

        await db.UserManager.SetLockoutEndDateAsync(expired, DateTimeOffset.UtcNow.AddDays(-1));
        await db.UserManager.SetLockoutEndDateAsync(active, DateTimeOffset.UtcNow.AddDays(1));

        var logger = new TestLogger<SuspensionCleanupService>();
        var service = new SuspensionCleanupService(db.ScopeFactory, logger);

        await service.CleanupAsync();

        db.Db.ChangeTracker.Clear();
        var expiredAfter = await db.Db.Users.AsNoTracking().SingleAsync(u => u.Id == expired.Id);
        var activeAfter = await db.Db.Users.AsNoTracking().SingleAsync(u => u.Id == active.Id);

        Assert.Null(expiredAfter.LockoutEnd);
        Assert.NotNull(activeAfter.LockoutEnd);
        Assert.Empty(logger.Entries);
    }

    [Fact]
    public async Task CleanupLogsErrorsInsteadOfSwallowingThem()
    {
        var logger = new TestLogger<SuspensionCleanupService>();
        var service = new SuspensionCleanupService(new ThrowingScopeFactory(), logger);

        await service.CleanupAsync();

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
    }

    [Fact]
    public void ExpiredSuspensionIsNotTreatedAsSuspended()
    {
        var user = new appdevPUPSCOUT.Models.ApplicationUser
        {
            LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(-1)
        };

        Assert.False(SuspensionPolicy.IsSuspended(user, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void ActiveSuspensionIsTreatedAsSuspended()
    {
        var user = new appdevPUPSCOUT.Models.ApplicationUser
        {
            LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(1)
        };

        Assert.True(SuspensionPolicy.IsSuspended(user, DateTimeOffset.UtcNow));
    }

    private sealed class ThrowingScopeFactory : IServiceScopeFactory
    {
        public IServiceScope CreateScope() => throw new InvalidOperationException("Simulated database failure.");
    }
}
