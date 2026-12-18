using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class FloorController : Controller
    {
        public IActionResult Index()
        {
            return View("~/Views/Admin/Floor/index.cshtml");
        }
    }
}