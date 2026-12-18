using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    [Authorize(Roles = "Admin")]
    public class ReportController : Controller
    {
        public IActionResult Index()
        {
            return View("~/Views/Admin/Report/Index.cshtml");
        }
    }
}