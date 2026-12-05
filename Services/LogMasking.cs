namespace appdevPUPSCOUT.Services;

public static class LogMasking
{
    public static string MaskEmail(string email)
    {
        var at = email.IndexOf('@');
        if (at <= 0) return "***";
        if (at == 1) return "***" + email.Substring(at);
        return email[0] + "***" + email.Substring(at);
    }
}
