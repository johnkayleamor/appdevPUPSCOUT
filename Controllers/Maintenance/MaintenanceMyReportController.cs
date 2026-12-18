using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using appdevPUPSCOUT.Data;
using appdevPUPSCOUT.Models;

namespace appdevPUPSCOUT.Controllers
{
    [Authorize(Roles = "MaintenancePersonnel")]
    public class MaintenanceMyReportController(
        ApplicationDbContext dbContext,
        UserManager<ApplicationUser> userManager) : Controller
    {
        public async Task<IActionResult> MaintenanceMyReport()
        {
            var user = await userManager.GetUserAsync(User);
            if (user is null) return Challenge();

            var tickets = await dbContext.Tickets
                .AsNoTracking()
                .Include(t => t.Room).ThenInclude(r => r!.Floor).ThenInclude(f => f!.Building)
                .Include(t => t.Equipment)
                .Where(t => t.ReporterId == user.Id)
                .OrderByDescending(t => t.CreatedAt)
                .ToListAsync();

            return View("~/Views/Maintenance/MaintenanceMyReport/MaintenanceMyReport.cshtml",
                tickets.Select(ReportViewModel.FromTicket).ToList());
        }
    }
}
