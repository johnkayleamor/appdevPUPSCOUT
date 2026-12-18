using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class TeacherPrivacyController : Controller
    {
        public IActionResult TeacherPrivacy()
        {
            return View("~/Views/User/Teacher/TeacherPrivacy.cshtml");
        }
    }
}