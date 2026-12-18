using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class ITHomeController : Controller
    {
        public IActionResult ITHome()
        {
            return View("~/Views/IT/ITHome.cshtml");
        }
    }
}