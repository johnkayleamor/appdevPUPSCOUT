using System.Net;
using System.Text.RegularExpressions;
using appdevPUPSCOUT.Areas.Identity.Pages.Account;
using appdevPUPSCOUT.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit.Abstractions;

namespace appdevPUPSCOUT.Tests;

public class OtpEnumerationTests(ITestOutputHelper output)
{
    [Fact]
    public async Task RegistrationRequestLooksTheSameForExistingAndNewEmail()
    {
        await using var db = new TestDb();
        await db.CreateUserAsync("student@pup.edu.ph", "Student");
        var config = TestConfig();
        var existingEmail = "student@pup.edu.ph";
        var newEmail = "new@pup.edu.ph";

        var firstExisting = await SubmitRegisterAsync(db, config, existingEmail);
        var firstNew = await SubmitRegisterAsync(db, config, newEmail);

        var existingCount = await OtpCountAsync(db, existingEmail, OtpService.EmailConfirmation);
        var newCount = await OtpCountAsync(db, newEmail, OtpService.EmailConfirmation);
        output.WriteLine($"Register #1 existing: {firstExisting} otpCount={existingCount}");
        output.WriteLine($"Register #1 new:      {firstNew} otpCount={newCount}");

        Assert.Equal(firstExisting, firstNew);
        Assert.Equal(1, existingCount);
        Assert.Equal(1, newCount);

        var secondExisting = await SubmitRegisterAsync(db, config, existingEmail);
        var secondNew = await SubmitRegisterAsync(db, config, newEmail);

        existingCount = await OtpCountAsync(db, existingEmail, OtpService.EmailConfirmation);
        newCount = await OtpCountAsync(db, newEmail, OtpService.EmailConfirmation);
        output.WriteLine($"Register #2 existing: {secondExisting} otpCount={existingCount}");
        output.WriteLine($"Register #2 new:      {secondNew} otpCount={newCount}");

        Assert.Equal(secondExisting, secondNew);
        Assert.Contains("Please wait", secondExisting.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, existingCount);
        Assert.Equal(1, newCount);
    }

    [Fact]
    public async Task ForgotPasswordRequestLooksTheSameForKnownAndUnknownEmail()
    {
        await using var db = new TestDb();
        await db.CreateUserAsync("student@pup.edu.ph", "Student");
        var config = TestConfig();
        var known = "student@pup.edu.ph";
        var unknown = "nobody@pup.edu.ph";

        var firstKnown = SubmitForgot(db, config, known);
        var firstUnknown = SubmitForgot(db, config, unknown);

        var knownCount = await OtpCountAsync(db, known, OtpService.PasswordReset);
        var unknownCount = await OtpCountAsync(db, unknown, OtpService.PasswordReset);
        output.WriteLine($"Forgot #1 known:   {firstKnown} otpCount={knownCount}");
        output.WriteLine($"Forgot #1 unknown: {firstUnknown} otpCount={unknownCount}");

        Assert.Equal(firstKnown, firstUnknown);
        Assert.Equal(1, knownCount);
        Assert.Equal(1, unknownCount);

        var secondKnown = SubmitForgot(db, config, known);
        var secondUnknown = SubmitForgot(db, config, unknown);

        knownCount = await OtpCountAsync(db, known, OtpService.PasswordReset);
        unknownCount = await OtpCountAsync(db, unknown, OtpService.PasswordReset);
        output.WriteLine($"Forgot #2 known:   {secondKnown} otpCount={knownCount}");
        output.WriteLine($"Forgot #2 unknown: {secondUnknown} otpCount={unknownCount}");

        Assert.Equal(secondKnown, secondUnknown);
        Assert.Contains("Please wait", secondKnown.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, knownCount);
        Assert.Equal(1, unknownCount);
    }

    [Fact]
    public async Task ForgotPasswordQueuesOneMessageForKnownAndUnknownEmail()
    {
        await using var db = new TestDb();
        await db.CreateUserAsync("student@pup.edu.ph", "Student");
        var config = TestConfig();

        SubmitForgot(db, config, "student@pup.edu.ph");
        SubmitForgot(db, config, "nobody@pup.edu.ph");

        Assert.True(db.EmailQueue.Reader.TryRead(out var knownMessage));
        Assert.True(db.EmailQueue.Reader.TryRead(out var unknownMessage));
        Assert.Equal("PasswordResetOtp", knownMessage.Type);
        Assert.Equal("PasswordResetSuppressed", unknownMessage.Type);
        Assert.DoesNotContain("nobody@pup.edu.ph", knownMessage.To, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Your password reset code", unknownMessage.Body, StringComparison.OrdinalIgnoreCase);
    }

    private static IConfiguration TestConfig()
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Registration:AllowedEmailDomains:0"] = "pup.edu.ph",
                ["Otp:MinRequestSeconds"] = "60"
            })
            .Build();
    }

    private static async Task<ResponseSnapshot> SubmitRegisterAsync(TestDb db, IConfiguration config, string email)
    {
        var page = new RegisterModel(
            db.UserManager,
            null!,
            new TestEmailSender(),
            db.RoleManager,
            new OtpService(db.Db, config),
            config,
            db.EmailQueue);
        Attach(page);
        page.Input = new RegisterModel.InputModel
        {
            Email = email,
            Password = "Password1",
            ConfirmPassword = "Password1",
            Role = "Student"
        };

        var result = await page.OnPostAsync();
        return Snapshot(result, page, Message(page));
    }

    private static ResponseSnapshot SubmitForgot(TestDb db, IConfiguration config, string email)
    {
        var page = new ForgotPasswordModel(
            db.UserManager,
            new TestEmailSender(),
            new OtpService(db.Db, config),
            config,
            db.EmailQueue);
        Attach(page);
        page.Input = new ForgotPasswordModel.InputModel { Email = email };

        var result = page.OnPostAsync().GetAwaiter().GetResult();
        var message = page.TempData["Error"] as string ?? string.Empty;
        return Snapshot(result, page, message);
    }

    private static ResponseSnapshot Snapshot(IActionResult result, PageModel page, string message)
    {
        var status = result switch
        {
            PageResult => StatusCodes.Status200OK,
            RedirectToPageResult => StatusCodes.Status302Found,
            _ => StatusCodes.Status500InternalServerError
        };
        var pageName = result is RedirectToPageResult redirect ? redirect.PageName ?? "ResetPassword" : "Register";
        var headers = string.Join("; ", page.HttpContext.Response.Headers
            .OrderBy(header => header.Key, StringComparer.Ordinal)
            .Select(header => $"{header.Key}={header.Value}"));

        // The retry time depends on when the request ran, so compare it as <time>.
        message = Regex.Replace(message, @"after \d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}Z", "after <time>");

        return new ResponseSnapshot(status, result.GetType().Name, pageName, message, headers);
    }

    private static string Message(PageModel page)
    {
        return string.Join(" | ", page.ModelState[string.Empty]!.Errors.Select(error => error.ErrorMessage));
    }

    private static Task<int> OtpCountAsync(TestDb db, string email, string purpose)
    {
        return db.Db.OtpCodes.CountAsync(code =>
            code.Email == email.ToLowerInvariant() && code.Purpose == purpose);
    }

    private static void Attach(PageModel page)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Connection.RemoteIpAddress = IPAddress.Loopback;
        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        page.PageContext = new PageContext(actionContext);
        page.Url = new FakeUrlHelper(actionContext);
        page.TempData = new TempDataDictionary(httpContext, new TestTempDataProvider());
    }

    private sealed record ResponseSnapshot(int Status, string ResultType, string PageName, string Message, string Headers)
    {
        public override string ToString()
            => $"{Status} {ResultType} page={PageName} message=\"{Message}\" headers=\"{Headers}\"";
    }
}
