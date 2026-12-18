using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using appdevPUPSCOUT.Data;
using appdevPUPSCOUT.Models;

namespace appdevPUPSCOUT.Controllers
{
    [Authorize(Roles = "MaintenancePersonnel")]
    public class MaintenanceTicketDetailsController(
        ApplicationDbContext dbContext,
        UserManager<ApplicationUser> userManager) : Controller
    {
        public async Task<IActionResult> MaintenanceTicketDetails(int id)
        {
            var user = await userManager.GetUserAsync(User);
            if (user is null) return Challenge();

            var ticket = await dbContext.Tickets
                .AsNoTracking()
                .Include(t => t.Room).ThenInclude(r => r!.Floor).ThenInclude(f => f!.Building)
                .Include(t => t.Equipment)
                .Include(t => t.Reporter)
                .Include(t => t.Assignee)
                .Include(t => t.Notes).ThenInclude(n => n.Author)
                .Include(t => t.Comments).ThenInclude(c => c.Author)
                .Include(t => t.StatusHistory).ThenInclude(h => h.ChangedBy)
                .FirstOrDefaultAsync(t => t.Id == id);

            if (ticket is null) return NotFound();
            if (ticket.ReporterId != user.Id && ticket.AssigneeId != user.Id) return Forbid();

            return View("~/Views/Maintenance/MaintenanceTicketDetails/MaintenanceTicketDetails.cshtml", ticket);
        }
    }
}
