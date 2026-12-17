using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers
{
    public class UserMyReportController : Controller
    {
        public IActionResult UserMyReport()
        {
            return View("~/Views/User/UserMyReport/UserMyReport.cshtml");
        }
    }
}
