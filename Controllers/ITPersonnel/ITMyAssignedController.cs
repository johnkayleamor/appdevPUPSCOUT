using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class ITMyAssignedController : Controller
    {
        public IActionResult ITMyAssigned()
        {
            return View("~/Views/IT/ITMyAssigned/ITMyAssigned.cshtml");
        }
    }
}