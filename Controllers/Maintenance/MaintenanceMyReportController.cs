using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    public class MaintenanceMyReportController : Controller
    {
        public IActionResult MaintenanceMyReport()
        {
            return View("~/Views/Maintenance/MaintenanceMyReport/MaintenanceMyReport.cshtml");
        }
    }
}