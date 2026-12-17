using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class UserFloorController : Controller
    {
        public IActionResult UserFloor()
        {
            return View("~/Views/User/UserFloor/UserFloor.cshtml");
        }
    }
}