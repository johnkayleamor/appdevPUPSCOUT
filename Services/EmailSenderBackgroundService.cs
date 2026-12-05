using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace appdevPUPSCOUT.Services;

public sealed class EmailSenderBackgroundService(IServiceScopeFactory scopeFactory, IEmailQueue queue, ILogger<EmailSenderBackgroundService> logger) : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory = scopeFactory;
    private readonly IEmailQueue _queue = queue;
    private readonly ILogger<EmailSenderBackgroundService> _logger = logger;

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        // No more messages will be queued after this point.
        _queue.Complete();

        // Wait for the queue to drain, but do not block shutdown forever.
        using var drainTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        drainTimeout.CancelAfter(TimeSpan.FromSeconds(10));
        await base.StopAsync(drainTimeout.Token);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var message in _queue.Reader.ReadAllAsync(stoppingToken))
            {
                if (message.Type == "PasswordResetSuppressed")
                {
                    continue;
                }

                await SendWithRetryAsync(message, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            while (_queue.Reader.TryRead(out var message))
            {
                await SendWithRetryAsync(message, CancellationToken.None);
            }
        }
    }

    private async Task SendWithRetryAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var sender = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UI.Services.IEmailSender>();
                await sender.SendEmailAsync(message.To, message.Subject, message.Body);
                return;
            }
            catch when (attempt < 3)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken == CancellationToken.None ? CancellationToken.None : cancellationToken);
            }
            catch
            {
                // Log once after the last attempt. Never log the body or OTP.
                _logger.LogError("Email send failed after 3 attempts (type {Type}, to {MaskedEmail}).", message.Type, LogMasking.MaskEmail(message.To));
                return;
            }
        }
    }
}
