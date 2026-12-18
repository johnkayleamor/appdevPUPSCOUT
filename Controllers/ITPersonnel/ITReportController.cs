using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class ITReportController : Controller
    {
        public IActionResult ITReport()
        {
            return View("~/Views/IT/ITReport/ITReport.cshtml");
        }
    }
}