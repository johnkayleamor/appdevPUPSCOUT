using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    public class MyAssignedController : Controller
    {
        public IActionResult MyAssigned()
        {
          
            return View("~/Views/Admin/MyAssigned/MyAssigned.cshtml");
        }
    }
}