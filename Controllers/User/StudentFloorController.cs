using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class StudentFloorController : Controller
    {
        public IActionResult StudentFloor()
        {
          
            return View("~/Views/User/Student/StudentFloor/StudentFloor.cshtml");
        }
    }
}