using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class MaintenanceFloorController : Controller
    {
        public IActionResult MaintenanceFloor()
        {
            return View("~/Views/Maintenance/MaintenanceFloor/MaintenanceFloor.cshtml");
        }
    }
}