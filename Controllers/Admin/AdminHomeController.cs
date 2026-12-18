using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class AdminHomeController : Controller
    {
        [Authorize(Roles = "Admin")]
        public IActionResult Home()
        {
            return View("~/Views/Admin/Home/Home.cshtml");
        }
    }
}