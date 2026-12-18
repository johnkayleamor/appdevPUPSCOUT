using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using appdevPUPSCOUT.Data;
using appdevPUPSCOUT.Models;

namespace appdevPUPSCOUT.Controllers
{
    [Authorize(Roles = "Admin")]
    public class MyAssignedController(
        ApplicationDbContext dbContext,
        UserManager<ApplicationUser> userManager) : Controller
    {
        public async Task<IActionResult> MyAssigned()
        {
            var user = await userManager.GetUserAsync(User);
            if (user is null) return Challenge();

            var tickets = await dbContext.Tickets
                .AsNoTracking()
                .Include(t => t.Room).ThenInclude(r => r!.Floor).ThenInclude(f => f!.Building)
                .Include(t => t.Equipment)
                .Include(t => t.Reporter)
                .Where(t => t.AssigneeId == user.Id)
                .OrderByDescending(t => t.Priority)
                .ThenByDescending(t => t.CreatedAt)
                .ToListAsync();

            return View("~/Views/Admin/MyAssigned/MyAssigned.cshtml", tickets);
        }
    }
}
