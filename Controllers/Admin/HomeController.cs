using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using appdevPUPSCOUT.Models;

namespace appdevPUPSCOUT.Controllers;

public class HomeController : Controller
{
    public IActionResult Index()
    {
        if (User.IsInRole("Admin"))
        {
            return RedirectToAction("Home", "AdminHome");
        }
        if (User.IsInRole("Student"))
        {
            return RedirectToAction("StudentHome", "StudentHome");
        }
        if (User.IsInRole("Teacher"))
        {
            return RedirectToAction("TeacherHome", "TeacherHome");
        }
        if (User.IsInRole("ITPersonnel"))
        {
            return RedirectToAction("ITHome", "ITHome");
        }
        if (User.IsInRole("MaintenancePersonnel"))
        {
            return RedirectToAction("MaintenanceHome", "MaintenanceHome");
        }

        return View();
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
