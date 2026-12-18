using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    [Authorize(Roles = "Teacher")]
    public class TeacherReportController : Controller
    {
        public IActionResult TeacherReport()
        {
            return View("~/Views/User/Teacher/TeacherReport/TeacherReport.cshtml");
        }
    }
}