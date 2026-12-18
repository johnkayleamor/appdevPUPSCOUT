using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    public class StudentMyReportController : Controller
    {
        public IActionResult StudentMyReport()
        {
            
            return View("~/Views/User/Student/StudentMyReport/StudentMyReport.cshtml");
        }
    }
}
