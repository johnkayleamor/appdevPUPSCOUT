using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class MaintenanceAvailabilityController : Controller
    {
        public IActionResult MaintenanceAvailability()
        {
            return View("~/Views/Maintenance/MaintenanceAvailability/MaintenanceAvailability.cshtml");
        }
    }
}           