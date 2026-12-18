using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    [Authorize(Roles = "Student")]
    public class StudentReportController : Controller
    {
        public IActionResult StudentReport()
        {
            return View("~/Views/User/Student/StudentReport/StudentReport.cshtml");
        }
    }
}