using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using appdevPUPSCOUT.Data;
using appdevPUPSCOUT.Models;

namespace appdevPUPSCOUT.Services;

public class SuspensionCleanupService(IServiceScopeFactory scopeFactory, ILogger<SuspensionCleanupService> logger) : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory = scopeFactory;
    private readonly ILogger<SuspensionCleanupService> _logger = logger;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await CleanupAsync(stoppingToken);

            try
            {
                await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    public async Task CleanupAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            var now = DateTimeOffset.UtcNow;

            // SQLite cannot translate a DateTimeOffset comparison. Load only
            // users with a lockout, then compare the date in memory.
            var candidates = await dbContext.Users
                .Where(u => u.LockoutEnd != null)
                .ToListAsync(cancellationToken);

            var expired = candidates.Where(u => !u.IsDeactivated && u.LockoutEnd <= now);

            foreach (var user in expired)
            {
                await userManager.SetLockoutEndDateAsync(user, null);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Normal shutdown, not an error.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Suspension cleanup failed.");
        }
    }
}
