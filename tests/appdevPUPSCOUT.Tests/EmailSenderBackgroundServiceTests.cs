using appdevPUPSCOUT.Services;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace appdevPUPSCOUT.Tests;

public class EmailSenderBackgroundServiceTests
{
    [Fact]
    public async Task RetriesThreeTimesThenLogsOnceWithMaskedAddress()
    {
        var sender = new ThrowingEmailSender();
        var services = new ServiceCollection();
        services.AddScoped<IEmailSender>(_ => sender);
        await using var provider = services.BuildServiceProvider();

        var queue = new TestEmailQueue();
        var logger = new TestLogger<EmailSenderBackgroundService>();
        var service = new EmailSenderBackgroundService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            queue,
            logger);

        await service.StartAsync(CancellationToken.None);
        try
        {
            await queue.EnqueueAsync(new EmailMessage(
                "PasswordResetOtp",
                "juan@pup.edu.ph",
                "Reset your password",
                "Your password reset code is: <b>123456</b>."));

            await sender.ThirdAttempt.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await Task.Delay(200);
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
        }

        Assert.Equal(3, sender.Attempts);
        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains("j***@pup.edu.ph", entry.Message, StringComparison.Ordinal);
        Assert.Contains("PasswordResetOtp", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("juan@pup.edu.ph", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("123456", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StopAsyncCompletesTheQueueAndDrainsQueuedMessages()
    {
        var sender = new RecordingEmailSender();
        var services = new ServiceCollection();
        services.AddScoped<IEmailSender>(_ => sender);
        await using var provider = services.BuildServiceProvider();

        var queue = new TestEmailQueue();
        var logger = new TestLogger<EmailSenderBackgroundService>();
        var service = new EmailSenderBackgroundService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            queue,
            logger);

        await service.StartAsync(CancellationToken.None);
        await queue.EnqueueAsync(new EmailMessage(
            "EmailConfirmationOtp",
            "juan@pup.edu.ph",
            "Confirm your email",
            "Your verification code is: <b>123456</b>."));

        await service.StopAsync(CancellationToken.None);

        Assert.Equal(1, sender.Attempts);
        Assert.True(queue.Reader.Completion.IsCompleted);
    }

    private sealed class RecordingEmailSender : IEmailSender
    {
        private int _attempts;
        public int Attempts => _attempts;

        public Task SendEmailAsync(string email, string subject, string htmlMessage)
        {
            Interlocked.Increment(ref _attempts);
            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingEmailSender : IEmailSender
    {
        private int _attempts;
        public int Attempts => _attempts;
        public TaskCompletionSource ThirdAttempt { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task SendEmailAsync(string email, string subject, string htmlMessage)
        {
            if (Interlocked.Increment(ref _attempts) == 3)
            {
                ThirdAttempt.TrySetResult();
            }

            throw new InvalidOperationException("Simulated send failure.");
        }
    }
}
