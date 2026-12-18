using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    [Authorize(Roles = "ITPersonnel")]
    public class ITReportController : Controller
    {
        public IActionResult ITReport()
        {
            return View("~/Views/IT/ITReport/ITReport.cshtml");
        }
    }
}