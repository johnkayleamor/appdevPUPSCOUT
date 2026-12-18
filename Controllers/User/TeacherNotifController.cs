using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    public class TeacherNotifController : Controller
    {
        public IActionResult TeacherNotif()
        {
            return View("~/Views/User/Teacher/TeacherNotif/TeacherNotif.cshtml");
        }
    }
}