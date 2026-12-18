using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    public class NotifController : Controller
    {
        public IActionResult Notif()
        {
            return View("~/Views/Admin/Notif/Notif.cshtml");
        }
    }
}