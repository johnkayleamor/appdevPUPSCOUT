using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace appdevPUPSCOUT.Areas.Identity.Pages.Account;

// Public message page shown after a suspended/deactivated user is signed out.
[AllowAnonymous]
public class SuspendedModel(IConfiguration configuration) : PageModel
{
    private readonly IConfiguration _configuration = configuration;

    public bool IsDeactivated { get; private set; }
    public DateTime? Until { get; private set; }
    public string AppealContact { get; private set; } = "admin@pup.edu.ph";

    public void OnGet(string? state = null, string? until = null)
    {
        IsDeactivated = string.Equals(state, "deactivated", StringComparison.OrdinalIgnoreCase);

        if (!IsDeactivated && DateTime.TryParse(until, out var parsed))
        {
            Until = parsed.ToUniversalTime();
        }

        AppealContact = _configuration["Support:AppealContact"] ?? "admin@pup.edu.ph";
    }
}
