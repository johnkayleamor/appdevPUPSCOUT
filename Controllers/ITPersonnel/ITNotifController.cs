using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using appdevPUPSCOUT.Data;
using appdevPUPSCOUT.Models;

namespace appdevPUPSCOUT.Controllers
{
    [Authorize(Roles = "ITPersonnel")]
    public class ITNotifController(
        ApplicationDbContext dbContext,
        UserManager<ApplicationUser> userManager) : Controller
    {
        public async Task<IActionResult> ITNotif()
        {
            var user = await userManager.GetUserAsync(User);
            if (user is null) return Challenge();

            var notifications = await dbContext.Notifications
                .AsNoTracking()
                .Include(n => n.Ticket)
                .Where(n => n.UserId == user.Id)
                .OrderByDescending(n => n.CreatedAt)
                .ToListAsync();

            return View("~/Views/IT/ITNotif/ITNotif.cshtml", notifications);
        }
    }
}
