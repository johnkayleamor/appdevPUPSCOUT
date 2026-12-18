using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using appdevPUPSCOUT.Data;
using appdevPUPSCOUT.Models;

namespace appdevPUPSCOUT.Controllers
{
    [Authorize(Roles = "Teacher")]
    public class TeacherMyReportController(
        ApplicationDbContext dbContext,
        UserManager<ApplicationUser> userManager) : Controller
    {
        public async Task<IActionResult> TeacherMyReport()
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

            return View("~/Views/User/Teacher/TeacherMyReport/TeacherMyReport.cshtml",
                tickets.Select(ReportViewModel.FromTicket).ToList());
        }
    }
}
