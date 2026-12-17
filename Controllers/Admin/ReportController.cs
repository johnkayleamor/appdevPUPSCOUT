using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    public class ReportController : Controller
    {
        public IActionResult Index()
        {
            return View("~/Views/Admin/Report/Index.cshtml");
        }
    }
}