using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class ITNotifController : Controller
    {
        public IActionResult ITNotif()
        {
            return View("~/Views/IT/ITNotif/ITNotif.cshtml");
        }
    }
}