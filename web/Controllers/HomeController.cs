using System.Diagnostics;
using LicensePortal.Models;
using Microsoft.AspNetCore.Mvc;

namespace LicensePortal.Controllers;

public sealed class HomeController : Controller
{
    public IActionResult Index()
    {
        if (User.Identity?.IsAuthenticated != true) return RedirectToAction("Login", "Auth");
        return User.IsInRole("administrator") || User.IsInRole("license_manager")
            ? RedirectToAction("Dashboard", "Admin")
            : RedirectToAction("Index", "Portal");
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() => View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
}

