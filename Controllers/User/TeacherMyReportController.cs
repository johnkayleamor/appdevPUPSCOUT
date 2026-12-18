using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    public class TeacherMyReportController : Controller
    {
        public IActionResult TeacherMyReport()
        {
          
            return View("~/Views/User/Teacher/TeacherMyReport/TeacherMyReport.cshtml");
        }
    }
}
