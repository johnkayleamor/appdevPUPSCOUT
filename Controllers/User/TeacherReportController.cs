using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    public class TeacherReportController : Controller
    {
        public IActionResult TeacherReport()
        {
            return View("~/Views/User/Teacher/TeacherReport/TeacherReport.cshtml");
        }
    }
}