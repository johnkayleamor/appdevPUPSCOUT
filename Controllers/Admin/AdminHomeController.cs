using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class AdminHomeController : Controller
    {
        public IActionResult Home()
        {
            return View("~/Views/Admin/Home/Home.cshtml");
        }
    }
}