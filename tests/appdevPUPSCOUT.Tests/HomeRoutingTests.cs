using System.Security.Claims;
using appdevPUPSCOUT.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Tests;

public class HomeRoutingTests
{
    [Theory]
    [InlineData("Admin", "Home", "AdminHome")]
    [InlineData("Student", "StudentHome", "StudentHome")]
    [InlineData("Teacher", "TeacherHome", "TeacherHome")]
    [InlineData("ITPersonnel", "ITHome", "ITHome")]
    [InlineData("MaintenancePersonnel", "MaintenanceHome", "MaintenanceHome")]
    public void IndexRedirectsSignedInUsersToTheirRoleHome(
        string role,
        string expectedAction,
        string expectedController)
    {
        var controller = new HomeController();
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim(ClaimTypes.Role, role) },
                    authenticationType: "test"))
            }
        };

        var redirect = Assert.IsType<RedirectToActionResult>(controller.Index());

        Assert.Equal(expectedAction, redirect.ActionName);
        Assert.Equal(expectedController, redirect.ControllerName);
    }

    [Fact]
    public void IndexShowsPublicLandingForAnonymousVisitors()
    {
        var controller = new HomeController();
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext()
        };

        Assert.IsType<ViewResult>(controller.Index());
    }
}
