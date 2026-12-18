using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    public class MostReportedController : Controller
    {
        public IActionResult MostReported()
        {
            return RedirectToAction("MostReported", "Admin");
        }
    }
}