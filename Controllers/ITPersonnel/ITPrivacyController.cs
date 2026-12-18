using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class ITPrivacyController : Controller
    {
        public IActionResult ITPrivacy()
        {
            return View("~/Views/IT/ITPrivacy.cshtml");
        }
    }
}