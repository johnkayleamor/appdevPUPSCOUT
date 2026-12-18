using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    public class StudentReportController : Controller
    {
        public IActionResult StudentReport()
        {
            return View("~/Views/User/Student/StudentReport/StudentReport.cshtml");
        }
    }
}