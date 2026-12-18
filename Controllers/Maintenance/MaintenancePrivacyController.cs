using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class MaintenancePrivacyController : Controller
    {
        public IActionResult MaintenancePrivacy()
        {
            return View("~/Views/Maintenance/MaintenancePrivacy.cshtml");
        }
    }
}