using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    public class UserManagementController : Controller
    {
        public IActionResult UserManagement()
        {
            return RedirectToAction("Users", "Admin");
        }
    }
}