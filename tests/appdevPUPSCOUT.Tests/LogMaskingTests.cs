using appdevPUPSCOUT.Services;

namespace appdevPUPSCOUT.Tests;

public class LogMaskingTests
{
    [Theory]
    [InlineData("juan@pup.edu.ph", "j***@pup.edu.ph")]
    [InlineData("a@b.com", "***@b.com")]
    [InlineData("not-an-email", "***")]
    public void MaskEmailHidesTheLocalPart(string email, string expected)
    {
        Assert.Equal(expected, LogMasking.MaskEmail(email));
        Assert.DoesNotContain(email, LogMasking.MaskEmail(email), StringComparison.Ordinal);
    }
}
