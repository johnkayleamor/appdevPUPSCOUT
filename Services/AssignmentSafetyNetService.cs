using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace appdevPUPSCOUT.Services;

public class AssignmentSafetyNetService(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<AssignmentSafetyNetService> logger) : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory = scopeFactory;
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<AssignmentSafetyNetService> _logger = logger;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var intervalSeconds = _configuration.GetValue<int>("Assignment:SafetyNetIntervalSeconds", 60);
        var interval = TimeSpan.FromSeconds(Math.Clamp(intervalSeconds, 10, 300));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var workflow = scope.ServiceProvider.GetRequiredService<TicketWorkflowService>();
                await workflow.SweepAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Automatic assignment safety-net sweep failed.");
            }

            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
