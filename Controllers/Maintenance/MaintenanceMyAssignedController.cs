using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class MaintenanceMyAssignedController : Controller
    {
        public IActionResult MaintenanceMyAssigned()
        {
            return View("~/Views/Maintenance/MaintenanceMyAssigned/MaintenanceMyAssigned.cshtml");
        }
    }
}