using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    public class TicketController : Controller
    {
        public IActionResult Ticket(string tracking)
        {
            return View("~/Views/Admin/Ticket/Ticket.cshtml");
        }
    }
}