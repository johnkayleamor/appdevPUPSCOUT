using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class ITMyReportController : Controller
    {
        public IActionResult ITMyReport()
        {
            return View("~/Views/IT/ITMyReport/ITMyReport.cshtml");
        }
    }
}