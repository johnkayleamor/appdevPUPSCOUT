using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    public class MaintenanceNotifController : Controller
    {
        public IActionResult MaintenanceNotif()
        {
            return View("~/Views/Maintenance/MaintenanceNotif/MaintenanceNotif.cshtml");
        }
    }
}