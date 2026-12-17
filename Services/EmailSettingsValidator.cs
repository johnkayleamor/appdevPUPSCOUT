using System.Net.Mail;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace appdevPUPSCOUT.Services;

public static class EmailSettingsValidator
{
    public static void Validate(
        IConfiguration configuration,
        IHostEnvironment environment,
        Func<string, string?>? environmentVariable = null)
    {
        environmentVariable ??= Environment.GetEnvironmentVariable;

        var emailMode = configuration["Email:Mode"] ?? "Simulated";
        if (!string.Equals(emailMode, "Smtp", StringComparison.OrdinalIgnoreCase))
        {
            if (environment.IsProduction())
            {
                throw new InvalidOperationException(
                    "Simulated email mode is not allowed in Production. Set Email:Mode to \"Smtp\" and configure SMTP settings.");
            }

            return;
        }

        if (string.IsNullOrWhiteSpace(configuration["Email:Host"]))
        {
            throw new InvalidOperationException("Email:Host is required when Email:Mode is \"Smtp\".");
        }

        var portText = configuration["Email:Port"];
        if (!string.IsNullOrWhiteSpace(portText)
            && (!int.TryParse(portText, out var port) || port is < 1 or > 65535))
        {
            throw new InvalidOperationException("Email:Port must be an integer between 1 and 65535.");
        }

        var senderAddress = configuration["Email:SenderAddress"];
        if (string.IsNullOrWhiteSpace(senderAddress)
            || !MailAddress.TryCreate(senderAddress.Trim(), out _))
        {
            throw new InvalidOperationException(
                "Email:SenderAddress must be a valid email address when Email:Mode is \"Smtp\".");
        }

        var username = configuration["Email:Username"];
        if (environment.IsProduction() && string.IsNullOrWhiteSpace(username))
        {
            throw new InvalidOperationException(
                "Email:Username is required when Email:Mode is \"Smtp\" in Production.");
        }

        if (!string.IsNullOrWhiteSpace(username))
        {
            var password = configuration["Email:Password"];
            if (string.IsNullOrWhiteSpace(password))
            {
                password = environmentVariable("EMAIL_PASSWORD");
            }

            if (string.IsNullOrWhiteSpace(password))
            {
                throw new InvalidOperationException(
                    "Email:Password or EMAIL_PASSWORD is required when Email:Username is configured.");
            }
        }
    }
}
