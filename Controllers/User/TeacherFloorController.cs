using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class TeacherFloorController : Controller
    {
        public IActionResult TeacherFloor()
        {
            return View("~/Views/User/Teacher/TeacherFloor/TeacherFloor.cshtml");
        }
    }
}



