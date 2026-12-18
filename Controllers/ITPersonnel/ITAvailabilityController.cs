using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class ITAvailabilityController : Controller
    {
        public IActionResult ITAvailability()
        {
            return View("~/Views/IT/ITAvailability/ITAvailability.cshtml");
        }
    }
}           