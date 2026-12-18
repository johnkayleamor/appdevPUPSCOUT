using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class StudentPrivacyController : Controller
    {
        public IActionResult StudentPrivacy()
        {
            return View("~/Views/User/Student/StudentPrivacy.cshtml");
        }
    }
}