using Microsoft.AspNetCore.Identity.UI.Services;

namespace appdevPUPSCOUT.Services;

public class SimulatedEmailSender(ILogger<SimulatedEmailSender> logger) : IEmailSender, IAppEmailService
{
    public Task SendEmailAsync(string email, string subject, string htmlMessage)
    {
        try
        {
            // Log only a masked address. The full message goes to emails.txt
            // so developers can still read OTP codes there.
            logger.LogInformation("Simulated email to {MaskedEmail}.", LogMasking.MaskEmail(email));

            var path = Path.Combine(Directory.GetCurrentDirectory(), "emails.txt");
            File.AppendAllText(path, $"To: {email}\nSubject: {subject}\n{htmlMessage}\n---\n");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to write simulated email.");
        }

        return Task.CompletedTask;
    }
}
