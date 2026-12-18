using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    public class UserManagementController : Controller
    {
        public IActionResult UserManagement()
        {
            
            return View("~/Views/Admin/UserManagement/UserManagement.cshtml");
        }
    }
}