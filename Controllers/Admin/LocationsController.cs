using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    public class LocationsController : Controller
    {
        public IActionResult Locations()
        {
            return RedirectToAction("Locations", "Admin");
        }
    }
}