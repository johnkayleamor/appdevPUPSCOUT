using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    [Authorize(Roles = "MaintenancePersonnel")]
    public class MaintenanceReportController : Controller
    {
        public IActionResult MaintenanceReport()
        {
            return View("~/Views/Maintenance/MaintenanceReport/MaintenanceReport.cshtml");
        }
    }
}