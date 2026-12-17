using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    public class ResolutionWorkloadController : Controller
    {
        public IActionResult ResolutionWorkload()
        {
            return View("~/Views/Admin/ResolutionWorkload/ResolutionWorkload.cshtml");
        }
    }
}