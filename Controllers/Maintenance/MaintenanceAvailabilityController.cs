using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using appdevPUPSCOUT.Models;

namespace appdevPUPSCOUT.Controllers
{
    [Authorize(Roles = "MaintenancePersonnel")]
    public class MaintenanceAvailabilityController(UserManager<ApplicationUser> userManager) : Controller
    {
        public async Task<IActionResult> MaintenanceAvailability()
        {
            var user = await userManager.GetUserAsync(User);
            if (user is null) return Challenge();

            return View("~/Views/Maintenance/MaintenanceAvailability/MaintenanceAvailability.cshtml", user);
        }
    }
}
