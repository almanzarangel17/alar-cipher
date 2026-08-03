using System.Security.Claims;
using LicensePortal.Models;
using LicensePortal.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LicensePortal.Controllers;

[Authorize(Roles = "administrator,license_manager")]
public sealed class AdminController(LicenseRepository repository, LicenseCryptoService crypto, RedirectPolicy redirects) : Controller
{
    private Guid CurrentUserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public async Task<IActionResult> Dashboard() => View(await repository.GetDashboardAsync());

    [Authorize(Roles = "administrator")]
    public async Task<IActionResult> Users() => View(await repository.GetUsersAsync());

    [Authorize(Roles = "administrator")]
    [HttpGet]
    public IActionResult CreateUser() => View(new CreateUserViewModel());

    [Authorize(Roles = "administrator")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateUser(CreateUserViewModel model)
    {
        if (model.RoleCode is not ("customer" or "administrator"))
            ModelState.AddModelError(nameof(model.RoleCode), "Rol no disponible.");
        if (!ModelState.IsValid) return View(model);
        try
        {
            await repository.CreateUserAsync(model, CurrentUserId);
            TempData["Success"] = "Usuario creado correctamente.";
            return RedirectToAction(nameof(Users));
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            return View(model);
        }
    }

    [Authorize(Roles = "administrator")]
    [HttpGet]
    public async Task<IActionResult> EditUserProfile(Guid id)
    {
        var model = await repository.GetUserProfileForEditAsync(id);
        return model is null ? NotFound() : View(model);
    }

    [Authorize(Roles = "administrator")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditUserProfile(EditUserProfileViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        try
        {
            if (!await repository.UpdateUserProfileAsync(model)) return NotFound();
            TempData["Success"] = "Perfil actualizado.";
            return RedirectToAction(nameof(Users));
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            return View(model);
        }
    }

    [Authorize(Roles = "administrator")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleUser(Guid id)
    {
        try
        {
            await repository.ToggleUserAsync(id, CurrentUserId);
            TempData["Success"] = "Estado del usuario actualizado.";
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Users));
    }

    public async Task<IActionResult> Licenses(string? customer = null, string? plan = null)
    {
        var licenses = await repository.GetAdminLicensesAsync();
        var visibleLicenses = ApplyLicenseFilters(
            licenses.Where(x => !string.Equals(x.Status, "revoked", StringComparison.OrdinalIgnoreCase)),
            customer,
            plan).ToArray();
        SetLicenseFilterViewData(licenses, customer, plan, isRevokedScreen: false);
        return View(visibleLicenses);
    }

    public async Task<IActionResult> RevokedLicenses(string? customer = null, string? plan = null)
    {
        var licenses = await repository.GetAdminLicensesAsync();
        var visibleLicenses = ApplyLicenseFilters(
            licenses.Where(x => string.Equals(x.Status, "revoked", StringComparison.OrdinalIgnoreCase)),
            customer,
            plan).ToArray();
        SetLicenseFilterViewData(licenses, customer, plan, isRevokedScreen: true);
        return View("Licenses", visibleLicenses);
    }

    [Authorize(Roles = "administrator")]
    public async Task<IActionResult> Plans() => View(await repository.GetPlansAsync());

    [Authorize(Roles = "administrator")]
    [HttpGet]
    public async Task<IActionResult> CreatePlan()
    {
        var products = await repository.GetProductOptionsAsync();
        return View(new EditPlanViewModel
        {
            ProductId = products.FirstOrDefault()?.ProductId ?? Guid.Empty,
            ValidityDays = 365,
            MaxDevicesPerUser = 1,
            OfflineGraceHours = 24,
            Products = products
        });
    }

    [Authorize(Roles = "administrator")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreatePlan(EditPlanViewModel model)
    {
        var products = await repository.GetProductOptionsAsync();
        if (model.ProductId == Guid.Empty && products.Count > 0) model.ProductId = products[0].ProductId;
        if (!ModelState.IsValid)
        {
            model.Products = products;
            return View(model);
        }
        try
        {
            await repository.CreatePlanAsync(model);
            TempData["Success"] = "Plan creado.";
            return RedirectToAction(nameof(Plans));
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            model.Products = products;
            return View(model);
        }
    }

    [Authorize(Roles = "administrator")]
    [HttpGet]
    public async Task<IActionResult> EditPlan(Guid id)
    {
        var model = await repository.GetPlanForEditAsync(id);
        return model is null ? NotFound() : View(model);
    }

    [Authorize(Roles = "administrator")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditPlan(EditPlanViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        if (!await repository.UpdatePlanAsync(model)) return NotFound();
        TempData["Success"] = "Plan actualizado.";
        return RedirectToAction(nameof(Plans));
    }

    [HttpGet]
    public async Task<IActionResult> CreateLicense()
    {
        var model = new CreateLicenseViewModel
        {
            Customers = await repository.GetCustomerOptionsAsync(),
            Plans = await repository.GetPlanOptionsAsync()
        };
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateLicense(CreateLicenseViewModel model)
    {
        if (!redirects.IsSafeTemplate(model.RedirectTemplate))
            ModelState.AddModelError(nameof(model.RedirectTemplate), "Usa una URL http/https, un protocolo de escritorio o una ruta local segura. No se permiten file:, javascript:, data: ni vbscript:.");
        if (!ModelState.IsValid)
        {
            model.Customers = await repository.GetCustomerOptionsAsync();
            model.Plans = await repository.GetPlanOptionsAsync();
            return View(model);
        }
        try
        {
            var payload = await repository.CreateLicenseAsync(model, CurrentUserId);
            await crypto.SignAndActivateAsync(payload);
            TempData["Success"] = "Licencia emitida y asignada al cliente.";
            return RedirectToAction(nameof(Licenses));
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            model.Customers = await repository.GetCustomerOptionsAsync();
            model.Plans = await repository.GetPlanOptionsAsync();
            return View(model);
        }
    }

    [HttpGet]
    public async Task<IActionResult> EditLicenseRedirect(Guid id)
    {
        var model = await repository.GetLicenseRedirectForEditAsync(id);
        return model is null ? NotFound() : View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditLicenseRedirect(EditLicenseRedirectViewModel model)
    {
        if (!redirects.IsSafeTemplate(model.RedirectTemplate))
            ModelState.AddModelError(nameof(model.RedirectTemplate), "Usa una URL http/https, un protocolo de escritorio o una ruta local segura. No se permiten file:, javascript:, data: ni vbscript:.");
        if (!ModelState.IsValid) return View(model);

        var payload = await repository.UpdateLicenseRedirectAsync(model.LicenseId, model.RedirectTemplate, CurrentUserId);
        if (payload is null) return NotFound();
        await crypto.SignAndActivateAsync(payload);
        TempData["Success"] = "Destino actualizado y licencia firmada nuevamente.";
        return RedirectToAction(nameof(Licenses));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RevokeLicense(Guid id)
    {
        await repository.RevokeLicenseAsync(id, CurrentUserId);
        await crypto.GenerateRevocationPackageAsync();
        TempData["Success"] = "Licencia revocada.";
        return RedirectToAction(nameof(Licenses));
    }

    private static IEnumerable<AdminLicenseItem> ApplyLicenseFilters(IEnumerable<AdminLicenseItem> licenses,
        string? customer, string? plan)
    {
        if (!string.IsNullOrWhiteSpace(customer))
            licenses = licenses.Where(x => string.Equals(x.CustomerName, customer, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(plan))
            licenses = licenses.Where(x => string.Equals(x.PlanName, plan, StringComparison.OrdinalIgnoreCase));
        return licenses;
    }

    private void SetLicenseFilterViewData(IReadOnlyList<AdminLicenseItem> licenses, string? customer, string? plan,
        bool isRevokedScreen)
    {
        ViewBag.SelectedCustomer = customer ?? string.Empty;
        ViewBag.SelectedPlan = plan ?? string.Empty;
        ViewBag.IsRevokedScreen = isRevokedScreen;
        ViewBag.RevokedCount = licenses.Count(x => string.Equals(x.Status, "revoked", StringComparison.OrdinalIgnoreCase));
        ViewBag.FilterCustomers = licenses
            .Select(x => x.CustomerName)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x)
            .ToArray();
        ViewBag.FilterPlans = licenses
            .Select(x => x.PlanName)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x)
            .ToArray();
    }
}
