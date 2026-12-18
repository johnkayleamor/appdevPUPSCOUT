using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class AdminPrivacyController : Controller
    {
        public IActionResult Privacy()
        {
            return View("~/Views/Admin/Privacy/Privacy.cshtml");
        }
    }
}