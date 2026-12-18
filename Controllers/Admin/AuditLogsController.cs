using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class AuditLogsController : Controller
    {
        public IActionResult AuditLogs()
        {
            return RedirectToAction("AuditLogs", "Admin");
        }
    }
}