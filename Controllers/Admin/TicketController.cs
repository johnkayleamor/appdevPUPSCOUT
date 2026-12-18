using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using appdevPUPSCOUT.Data;

namespace appdevPUPSCOUT.Controllers
{
    [Authorize(Roles = "Admin")]
    public class TicketController(ApplicationDbContext dbContext) : Controller
    {
        public async Task<IActionResult> Ticket(int id)
        {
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

            return View("~/Views/Admin/Ticket/Ticket.cshtml", ticket);
        }
    }
}
