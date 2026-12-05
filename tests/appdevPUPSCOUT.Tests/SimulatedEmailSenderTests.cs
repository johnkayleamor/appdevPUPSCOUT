using appdevPUPSCOUT.Services;

namespace appdevPUPSCOUT.Tests;

[CollectionDefinition("NoParallelCwd", DisableParallelization = true)]
public class NoParallelCwdCollection
{
}

[Collection("NoParallelCwd")]
public class SimulatedEmailSenderTests
{
    [Fact]
    public async Task LogsMaskedAddressAndKeepsCodeOnlyInEmailsFile()
    {
        var logger = new TestLogger<SimulatedEmailSender>();
        var sender = new SimulatedEmailSender(logger);
        var email = "juan@pup.edu.ph";
        var code = "123456";

        var originalDirectory = Directory.GetCurrentDirectory();
        var tempDirectory = Directory.CreateTempSubdirectory("pupscout-email-");
        Directory.SetCurrentDirectory(tempDirectory.FullName);
        try
        {
            await sender.SendEmailAsync(
                email,
                "Confirm your email",
                $"Your verification code is: <b>{code}</b>. It expires in 10 minutes.");

            var logs = string.Join("\n", logger.Messages);
            Assert.Contains("j***@pup.edu.ph", logs, StringComparison.Ordinal);
            Assert.DoesNotContain(email, logs, StringComparison.Ordinal);
            Assert.DoesNotContain(code, logs, StringComparison.Ordinal);

            var fileText = await File.ReadAllTextAsync(Path.Combine(tempDirectory.FullName, "emails.txt"));
            Assert.Contains(email, fileText, StringComparison.Ordinal);
            Assert.Contains(code, fileText, StringComparison.Ordinal);
        }
        finally
        {
            Directory.SetCurrentDirectory(originalDirectory);
            tempDirectory.Delete(recursive: true);
        }
    }
}
