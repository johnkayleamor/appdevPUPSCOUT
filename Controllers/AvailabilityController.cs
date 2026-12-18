using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using appdevPUPSCOUT.Models;
using appdevPUPSCOUT.Services;

namespace appdevPUPSCOUT.Controllers;

[Authorize(Roles = "ITPersonnel,MaintenancePersonnel")]
public class AvailabilityController(
    UserManager<ApplicationUser> userManager,
    PersonnelAvailabilityService availabilityService) : Controller
{
    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly PersonnelAvailabilityService _availabilityService = availabilityService;

    public async Task<IActionResult> Index()
    {
        if (!User.IsInRole("ITPersonnel") && !User.IsInRole("MaintenancePersonnel"))
        {
            return Forbid();
        }

        var user = await _userManager.GetUserAsync(User);
        if (user is null) return Challenge();

        return View(user);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(PersonnelAvailability availability, string? returnUrl = null)
    {
        if (!User.IsInRole("ITPersonnel") && !User.IsInRole("MaintenancePersonnel"))
        {
            return Forbid();
        }

        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Availability must be Available, Busy, or Off duty.";
            return RedirectBack(returnUrl);
        }

        var user = await _userManager.GetUserAsync(User);
        if (user is null) return Challenge();

        var result = await _availabilityService.ChangeAsync(
            user.Id,
            availability,
            user.MaxOpenTickets,
            updateMaxOpenTickets: false,
            user.Id,
            user.Email,
            isAdmin: false);

        if (!result.Success)
        {
            TempData["Error"] = result.Error;
        }
        else
        {
            TempData["Message"] = "Availability updated.";
        }

        return RedirectBack(returnUrl);
    }

    private IActionResult RedirectBack(string? returnUrl)
    {
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }
        return RedirectToAction(nameof(Index));
    }
}
