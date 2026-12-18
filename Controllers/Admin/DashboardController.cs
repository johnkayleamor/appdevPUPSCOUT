using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class DashboardController : Controller
    {
        public IActionResult Dashboard()
        {
            return RedirectToAction("Dashboard", "Admin");
        }
    }
}