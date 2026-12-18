using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    public class StudentNotifController : Controller
    {
        public IActionResult StudentNotif()
        {
            return View("~/Views/User/Student/StudentNotif/StudentNotif.cshtml");
        }
    }
}