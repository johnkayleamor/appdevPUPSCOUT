using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    public class MaintenanceTicketDetailsController : Controller
    {
        public IActionResult MaintenanceTicketDetails()
        {
            return View("~/Views/Maintenance/MaintenanceTicketDetails/MaintenanceTicketDetails.cshtml");
        }
    }
}
