using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    public class TicketController : Controller
    {
        public IActionResult Ticket()
        {
            return View("~/Views/Admin/Ticket/Ticket.cshtml");
        }
    }
}