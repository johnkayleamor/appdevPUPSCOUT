using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class StudentHomeController : Controller
    {
        public IActionResult StudentHome()
        {
            return View("~/Views/User/Student/StudentHome.cshtml");
        }    }
}