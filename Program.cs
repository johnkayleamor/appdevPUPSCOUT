using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using appdevPUPSCOUT.Data;
using appdevPUPSCOUT.Models;
using appdevPUPSCOUT.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlite(connectionString));

// Developer exception page/filter is only useful (and safe) in Development.
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddDatabaseDeveloperPageExceptionFilter();
}

builder.Services.AddDefaultIdentity<ApplicationUser>(options =>
{
    options.SignIn.RequireConfirmedAccount = true;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.AllowedForNewUsers = true;
})
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>();

// Re-check the security stamp on every request, so role changes and password
// resets take effect immediately and old cookies stop working.
builder.Services.Configure<SecurityStampValidatorOptions>(options =>
{
    options.ValidationInterval = TimeSpan.Zero;
});

var emailMode = builder.Configuration["Email:Mode"] ?? "Simulated";
if (string.Equals(emailMode, "Smtp", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddTransient<Microsoft.AspNetCore.Identity.UI.Services.IEmailSender, appdevPUPSCOUT.Services.SmtpEmailSender>();
    builder.Services.AddTransient<appdevPUPSCOUT.Services.IAppEmailService, appdevPUPSCOUT.Services.SmtpEmailSender>();
}
else
{
    // Simulated email writes messages (including OTP codes) to disk.
    // Refuse to run that mode in Production so secrets are not leaked.
    if (builder.Environment.IsProduction())
    {
        throw new InvalidOperationException("Simulated email mode is not allowed in Production. Set Email:Mode to \"Smtp\" and configure SMTP settings.");
    }

    builder.Services.AddTransient<Microsoft.AspNetCore.Identity.UI.Services.IEmailSender, appdevPUPSCOUT.Services.SimulatedEmailSender>();
    builder.Services.AddTransient<appdevPUPSCOUT.Services.IAppEmailService, appdevPUPSCOUT.Services.SimulatedEmailSender>();
}
builder.Services.AddScoped<appdevPUPSCOUT.Services.OtpService>();
builder.Services.AddScoped<appdevPUPSCOUT.Services.TrackingNumberGenerator>();
builder.Services.AddScoped<appdevPUPSCOUT.Services.TicketWorkflowService>();
builder.Services.AddScoped<appdevPUPSCOUT.Services.RoutingService>();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<appdevPUPSCOUT.Services.PriorityService>();
builder.Services.AddScoped<appdevPUPSCOUT.Services.LookupCacheService>();
builder.Services.AddScoped<appdevPUPSCOUT.Services.AuditService>();
builder.Services.AddScoped<appdevPUPSCOUT.Services.NotificationService>();
builder.Services.AddSingleton<appdevPUPSCOUT.Services.ReportSubmissionLimiter>();
builder.Services.AddSingleton<appdevPUPSCOUT.Services.IEmailQueue, appdevPUPSCOUT.Services.EmailQueue>();
builder.Services.AddHostedService<appdevPUPSCOUT.Services.EmailSenderBackgroundService>();
builder.Services.AddHostedService<appdevPUPSCOUT.Services.OtpCleanupService>();
builder.Services.AddHostedService<appdevPUPSCOUT.Services.SuspensionCleanupService>();
builder.Services.AddHostedService<appdevPUPSCOUT.Services.AutoClosePendingVerificationService>();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
    options.SlidingExpiration = true;
    options.LoginPath = "/Identity/Account/Login";
    options.LogoutPath = "/Identity/Account/Logout";
    options.AccessDeniedPath = "/Identity/Account/AccessDenied";

    options.Events = new CookieAuthenticationEvents
    {
        OnValidatePrincipal = async context =>
        {
            var principal = context.Principal;
            if (principal?.Identity?.IsAuthenticated != true)
            {
                return;
            }

            var userManager = context.HttpContext.RequestServices
                .GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.GetUserAsync(principal);

            // F05: check the account on every request.
            var now = DateTimeOffset.UtcNow;
            var isSuspended = SuspensionPolicy.IsSuspended(user, now);
            if (user is null || user.IsDeactivated || isSuspended)
            {
                var state = (user is null || user.IsDeactivated) ? "deactivated" : "suspended";
                var until = state == "suspended" ? user!.LockoutEnd?.UtcDateTime.ToString("u") : null;
                var url = "/Identity/Account/Suspended?state=" + state;
                if (!string.IsNullOrEmpty(until))
                {
                    url += "&until=" + Uri.EscapeDataString(until);
                }

                // The middleware after UseAuthentication() reads this and redirects.
                context.HttpContext.Items["PupscoutBlockedUrl"] = url;

                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                return;
            }

            // Session invalidation for role changes and password resets.
            var securityStamp = await userManager.GetSecurityStampAsync(user);
            var cookieStamp = principal.FindFirst("AspNet.Identity.SecurityStamp")?.Value;
            if (!string.Equals(securityStamp, cookieStamp, StringComparison.Ordinal))
            {
                // A role change should keep the user signed in and simply apply
                // the new roles. A password reset should sign other sessions out.
                var dbRoles = await userManager.GetRolesAsync(user);
                var cookieRoles = principal.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList();
                var rolesChanged = !new HashSet<string>(dbRoles).SetEquals(cookieRoles);

                if (rolesChanged)
                {
                    var signInManager = context.HttpContext.RequestServices
                        .GetRequiredService<SignInManager<ApplicationUser>>();
                    var newPrincipal = await signInManager.CreateUserPrincipalAsync(user);
                    context.ReplacePrincipal(newPrincipal);
                    context.ShouldRenew = true;
                }
                else
                {
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                }
                return;
            }

            // Normal periodic refresh (also picks up current roles).
            await SecurityStampValidator.ValidatePrincipalAsync(context);
        }
    };
});
builder.Services.AddControllersWithViews();

var allowedEmailDomains = builder.Configuration.GetSection("Registration:AllowedEmailDomains").Get<string[]>() ?? Array.Empty<string>();
if (allowedEmailDomains.Length == 0)
{
    throw new InvalidOperationException("Registration:AllowedEmailDomains is required and must contain at least one domain.");
}

// Allow a full report with up to 5 photos at 5 MB each, plus a little overhead.
const long maxReportSize = 30 * 1024 * 1024;
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = maxReportSize);
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = maxReportSize;
    options.ValueCountLimit = 1024;
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Home/Error");
}

// HSTS applies to every non-development environment, including staging.
if (!app.Environment.IsDevelopment())
{
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

// Only trust forwarded IP headers from configured proxies (defaults to none beyond loopback).
// When deploying behind a proxy or host, add that proxy's address to ForwardedHeaders:KnownProxies.
var forwardedOptions = new Microsoft.AspNetCore.Builder.ForwardedHeadersOptions
{
    ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto
};
foreach (var proxy in builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? Array.Empty<string>())
{
    if (System.Net.IPAddress.TryParse(proxy, out var address))
    {
        forwardedOptions.KnownProxies.Add(address);
    }
}
app.UseForwardedHeaders(forwardedOptions);

// Add security headers to every response. Inline scripts use a per-request nonce.
// The current views also use inline style attributes, so style-src needs
// 'unsafe-inline'. No other inline script is allowed.
app.Use(async (context, next) =>
{
    var nonce = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
    context.Items["CspNonce"] = nonce;

    var csp = string.Join("; ", new[]
    {
        "default-src 'self'",
        $"script-src 'self' 'nonce-{nonce}' https://cdn.jsdelivr.net",
        "style-src 'self' 'unsafe-inline'",
        "img-src 'self' data: blob:",
        "font-src 'self'",
        "connect-src 'self'",
        "object-src 'none'",
        "base-uri 'self'",
        "form-action 'self'",
        "frame-ancestors 'none'"
    });

    context.Response.Headers["Content-Security-Policy"] = csp;
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";

    await next();
});

app.UseHttpsRedirection();

// Allowlist for Identity UI pages. Only the pages below stay reachable.
// Everything else under /Identity/Account (Manage, ConfirmEmail, ExternalLogin,
// LoginWith2fa, etc.) returns 404 for GET and POST. Static assets under
// /Identity/lib, /Identity/css and /Identity/js are not matched here.
var allowedIdentityPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
{
    "/identity/account/login",
    "/identity/account/logout",
    "/identity/account/register",
    "/identity/account/registerconfirmation",
    "/identity/account/forgotpassword",
    "/identity/account/forgotpasswordconfirmation",
    "/identity/account/resetpassword",
    "/identity/account/resetpasswordconfirmation",
    "/identity/account/accessdenied",
    "/identity/account/lockout",
    "/identity/account/suspended"
};

app.Use(async (context, next) =>
{
    var path = context.Request.Path.Value ?? string.Empty;

    // Only screen page requests under /Identity/Account.
    var isIdentityAccount = path.Equals("/Identity/Account", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/Identity/Account/", StringComparison.OrdinalIgnoreCase);

    if (isIdentityAccount)
    {
        // Ignore a trailing slash and letter case, but keep extra path segments,
        // so /Manage/Email/foo is still not in the allowlist.
        var normalized = path.TrimEnd('/').ToLowerInvariant();
        if (!allowedIdentityPaths.Contains(normalized))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
    }

    await next();
});

app.UseRouting();

app.UseAuthentication();

// If the cookie validator just signed someone out because their account is
// suspended or deactivated, send them to the message page.
app.Use(async (context, next) =>
{
    if (context.Items.TryGetValue("PupscoutBlockedUrl", out var blockedUrl) && blockedUrl is string url)
    {
        context.Response.Redirect(url);
        return;
    }

    await next();
});

app.UseAuthorization();

// Turn oversized uploads into a readable message instead of a connection drop.
app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (Microsoft.AspNetCore.Http.BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413RequestEntityTooLarge)
    {
        if (!context.Response.HasStarted)
        {
            context.Response.StatusCode = StatusCodes.Status413RequestEntityTooLarge;
            context.Response.ContentType = "text/plain";
            await context.Response.WriteAsync("The report is too large. Please upload at most 5 photos of 5 MB each.");
        }
    }
});

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapRazorPages()
   .WithStaticAssets();

using (var scope = app.Services.CreateScope())
{
    // Apply migrations before Identity queries so a fresh database starts cleanly.
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    db.Database.Migrate();

    var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

    string[] roles = { "Student", "Teacher", "ITPersonnel", "MaintenancePersonnel", "Admin" };
    foreach (var role in roles)
    {
        if (!await roleManager.RoleExistsAsync(role))
        {
            await roleManager.CreateAsync(new IdentityRole(role));
        }
    }

    // Seeded test accounts are Development-only. Passwords come from user secrets,
    // never from source code. In Production, create the first admin manually.
    if (app.Environment.IsDevelopment())
    {
        var logger = app.Logger;

        foreach (var role in roles)
        {
            var email = $"{role.ToLower()}@pup.edu.ph";
            // Per-role password wins; falls back to a shared dev password.
            var password = app.Configuration[$"SeedPasswords:{role}"]
                ?? app.Configuration["SeedUsers:Password"];

            if (string.IsNullOrWhiteSpace(password))
            {
                // No password configured in user secrets; skip creating this test user.
                logger.LogWarning("Missing seed password for {Role}: set SeedPasswords:{Role} or SeedUsers:Password in user secrets. Skipping seeded user {MaskedEmail}.", role, role, appdevPUPSCOUT.Services.LogMasking.MaskEmail(email));
                continue;
            }

            var user = await userManager.FindByEmailAsync(email);
            if (user is null)
            {
                user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
                await userManager.CreateAsync(user, password);
            }

            // Seeded accounts must also end up with exactly one role.
            var seededRoles = await userManager.GetRolesAsync(user);
            if (!(seededRoles.Count == 1 && string.Equals(seededRoles[0], role, StringComparison.Ordinal)))
            {
                await RoleAssignment.SetSingleRoleAsync(userManager, user, role);
            }
        }
    }

    // Promote an existing registered account to Admin in any environment,
    // but only when no active Admin exists and Bootstrap:AdminEmail is set.
    var bootstrapEmail = app.Configuration["Bootstrap:AdminEmail"];
    if (!string.IsNullOrWhiteSpace(bootstrapEmail))
    {
        var admins = await userManager.GetUsersInRoleAsync("Admin");
        var activeAdmins = admins.Where(u => !u.IsDeactivated && (u.LockoutEnd is null || u.LockoutEnd <= DateTimeOffset.UtcNow)).ToList();

        if (activeAdmins.Count == 0)
        {
            var target = await userManager.FindByEmailAsync(bootstrapEmail);
            if (target is not null)
            {
                if (!target.EmailConfirmed)
                {
                    app.Logger.LogWarning("Bootstrap:AdminEmail {MaskedEmail} is not email-confirmed; no promotion performed.", appdevPUPSCOUT.Services.LogMasking.MaskEmail(bootstrapEmail));
                }
                else
                {
                    // Replace all current roles with Admin. This user gets exactly one role.
                    var promotion = new appdevPUPSCOUT.Services.BootstrapAdminPromotionService(
                        userManager,
                        scope.ServiceProvider.GetRequiredService<appdevPUPSCOUT.Services.AuditService>());
                    await promotion.PromoteAsync(target);

                    app.Logger.LogWarning("Promoted {MaskedEmail} to Admin via Bootstrap:AdminEmail. Remove Bootstrap:AdminEmail now.", appdevPUPSCOUT.Services.LogMasking.MaskEmail(bootstrapEmail));
                }
            }
            else
            {
                app.Logger.LogWarning("Bootstrap:AdminEmail {MaskedEmail} was not found; no account was created or promoted.", appdevPUPSCOUT.Services.LogMasking.MaskEmail(bootstrapEmail));
            }
        }
    }

    // One-time safe copy of legacy photos from wwwroot/uploads to the new
    // non-public uploads folder. Old files are left in place.
    if (app.Environment.IsDevelopment())
    {
        var oldUploads = Path.Combine(app.Environment.WebRootPath, "uploads");
        var newUploads = Path.Combine(app.Environment.ContentRootPath, "uploads");
        if (Directory.Exists(oldUploads))
        {
            foreach (var oldFile in Directory.GetFiles(oldUploads, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(oldUploads, oldFile);
                var newFile = Path.Combine(newUploads, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(newFile)!);
                if (!File.Exists(newFile))
                {
                    File.Copy(oldFile, newFile);
                }
            }
            app.Logger.LogInformation("Copied legacy uploads from wwwroot/uploads to uploads. Old files were left in place.");
        }
    }

    if (!db.Rooms.Any())
    {
        var building = new Building { Name = "Main Building" };
        db.Buildings.Add(building);
        await db.SaveChangesAsync();
        var floor = new Floor { Name = "1st Floor", BuildingId = building.Id };
        db.Floors.Add(floor);
        await db.SaveChangesAsync();
        var room = new Room { Name = "Room 101", FloorId = floor.Id, IsActive = true };
        db.Rooms.Add(room);
        await db.SaveChangesAsync();
        db.Equipment.Add(new Equipment { Name = "Projector", RoomId = room.Id });
        await db.SaveChangesAsync();
    }
}

app.Run();
