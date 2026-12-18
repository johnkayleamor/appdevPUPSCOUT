using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class MaintenanceHomeController : Controller
    {
        public IActionResult MaintenanceHome()
        {
            return View("~/Views/Maintenance/MaintenanceHome.cshtml");
        }
    }
}