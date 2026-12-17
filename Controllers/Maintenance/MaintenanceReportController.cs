using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    public class MaintenanceReportController : Controller
    {
        public IActionResult MaintenanceReport()
        {
            return View("~/Views/Maintenance/MaintenanceReport/MaintenanceReport.cshtml");
        }
    }
}