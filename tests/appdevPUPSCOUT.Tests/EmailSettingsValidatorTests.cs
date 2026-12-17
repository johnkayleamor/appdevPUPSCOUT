using appdevPUPSCOUT.Services;
using Microsoft.Extensions.Configuration;

namespace appdevPUPSCOUT.Tests;

public class EmailSettingsValidatorTests
{
    [Fact]
    public void ProductionRejectsSimulatedMode()
    {
        var configuration = Build(new Dictionary<string, string?>
        {
            ["Email:Mode"] = "Simulated"
        });

        var error = Assert.Throws<InvalidOperationException>(() =>
            EmailSettingsValidator.Validate(configuration, Environment("Production"), _ => null));
        Assert.Contains("Simulated email mode is not allowed in Production", error.Message);
    }

    [Fact]
    public void SmtpRequiresHost()
    {
        var settings = ValidSmtp();
        settings.Remove("Email:Host");

        var error = Assert.Throws<InvalidOperationException>(() =>
            EmailSettingsValidator.Validate(Build(settings), Environment("Production"), _ => null));
        Assert.Contains("Email:Host", error.Message);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("65536")]
    [InlineData("not-a-port")]
    public void SmtpRequiresValidPort(string port)
    {
        var settings = ValidSmtp();
        settings["Email:Port"] = port;

        var error = Assert.Throws<InvalidOperationException>(() =>
            EmailSettingsValidator.Validate(Build(settings), Environment("Production"), _ => null));
        Assert.Contains("Email:Port", error.Message);
    }

    [Fact]
    public void SmtpRequiresValidSenderAddress()
    {
        var settings = ValidSmtp();
        settings["Email:SenderAddress"] = "not-an-email";

        var error = Assert.Throws<InvalidOperationException>(() =>
            EmailSettingsValidator.Validate(Build(settings), Environment("Production"), _ => null));
        Assert.Contains("Email:SenderAddress", error.Message);
    }

    [Fact]
    public void ProductionSmtpRequiresUsername()
    {
        var settings = ValidSmtp();
        settings["Email:Username"] = "";

        var error = Assert.Throws<InvalidOperationException>(() =>
            EmailSettingsValidator.Validate(Build(settings), Environment("Production"), _ => null));
        Assert.Contains("Email:Username", error.Message);
    }

    [Fact]
    public void ProductionSmtpRequiresPassword()
    {
        var settings = ValidSmtp();
        settings.Remove("Email:Password");

        var error = Assert.Throws<InvalidOperationException>(() =>
            EmailSettingsValidator.Validate(Build(settings), Environment("Production"), _ => null));
        Assert.Contains("Email:Password", error.Message);
    }

    [Fact]
    public void ProductionSmtpPasswordCanComeFromEnvironment()
    {
        var settings = ValidSmtp();
        settings.Remove("Email:Password");

        EmailSettingsValidator.Validate(Build(settings), Environment("Production"),
            name => name == "EMAIL_PASSWORD" ? "environment-secret" : null);
    }

    [Fact]
    public void ProductionSmtpWithRequiredSettingsIsAccepted()
    {
        EmailSettingsValidator.Validate(Build(ValidSmtp()), Environment("Production"), _ => null);
    }

    [Fact]
    public void NonProductionSmtpMayUseUnauthenticatedRelay()
    {
        var settings = ValidSmtp();
        settings["Email:Username"] = "";
        settings.Remove("Email:Password");

        EmailSettingsValidator.Validate(Build(settings), Environment("Smoke"), _ => null);
    }

    [Fact]
    public void ConfiguredUsernameRequiresPasswordOutsideProduction()
    {
        var settings = ValidSmtp();
        settings.Remove("Email:Password");

        var error = Assert.Throws<InvalidOperationException>(() =>
            EmailSettingsValidator.Validate(Build(settings), Environment("Staging"), _ => null));
        Assert.Contains("EMAIL_PASSWORD", error.Message);
    }

    private static Dictionary<string, string?> ValidSmtp() => new()
    {
        ["Email:Mode"] = "Smtp",
        ["Email:Host"] = "smtp.example.com",
        ["Email:Port"] = "587",
        ["Email:SenderAddress"] = "no-reply@example.com",
        ["Email:Username"] = "smtp-user",
        ["Email:Password"] = "smtp-secret"
    };

    private static IConfiguration Build(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    private static TestWebHostEnvironment Environment(string name) => new() { EnvironmentName = name };
}
