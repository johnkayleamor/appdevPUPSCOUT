using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class DashboardController : Controller
    {
        public IActionResult Dashboard()
        {
            return View("~/Views/Admin/Dashboard/Dashboard.cshtml");
        }
    }
}