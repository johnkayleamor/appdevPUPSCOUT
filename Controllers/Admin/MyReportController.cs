using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    public class MyReportController : Controller
    {
        public IActionResult MyReport()
        {
            return View("~/Views/Admin/MyReport/MyReport.cshtml");
        }
    }
}