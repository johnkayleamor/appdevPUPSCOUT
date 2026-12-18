using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using appdevPUPSCOUT.Models;

namespace appdevPUPSCOUT.Controllers
{
    [Authorize(Roles = "ITPersonnel")]
    public class ITAvailabilityController(UserManager<ApplicationUser> userManager) : Controller
    {
        public async Task<IActionResult> ITAvailability()
        {
            var user = await userManager.GetUserAsync(User);
            if (user is null) return Challenge();

            return View("~/Views/IT/ITAvailability/ITAvailability.cshtml", user);
        }
    }
}
