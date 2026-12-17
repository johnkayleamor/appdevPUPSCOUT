using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class AllTicketController : Controller
    {
        public IActionResult  AllTicket()
        {
            return View("~/Views/Admin/ AllTicket/ AllTicket.cshtml");
        }
    }
}