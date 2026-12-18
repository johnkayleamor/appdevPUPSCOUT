using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class TeacherHomeController : Controller
    {
        public IActionResult TeacherHome()
        {
            return View("~/Views/User/Teacher/TeacherHome.cshtml");
        }    }
}