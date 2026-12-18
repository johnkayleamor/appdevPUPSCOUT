using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class ITTicketDetailsController : Controller
    {
        public IActionResult ITTicketDetails()
        {
            return View("~/Views/IT/ITTicketDetails/ITTicketDetails.cshtml");
        }
    }
}