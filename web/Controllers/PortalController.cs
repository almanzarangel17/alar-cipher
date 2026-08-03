using System.Security.Claims;
using LicensePortal.Services;
using LicenseValidator.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LicensePortal.Controllers;

[Authorize]
public sealed class PortalController(LicenseRepository repository, LicenseCryptoService crypto) : Controller
{
    private Guid CurrentUserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public async Task<IActionResult> Index(bool showRevoked = true, string? q = null)
    {
        var licenses = await repository.GetMyLicensesAsync(CurrentUserId);
        var visibleLicenses = showRevoked ? licenses : licenses.Where(x => x.Status != "revoked").ToArray();
        if (!string.IsNullOrWhiteSpace(q))
            visibleLicenses = visibleLicenses
                .Where(x => (x.DisplayName ?? string.Empty).Contains(q.Trim(), StringComparison.OrdinalIgnoreCase))
                .ToArray();
        ViewBag.ShowRevoked = showRevoked;
        ViewBag.Search = q ?? string.Empty;
        ViewBag.RevokedCount = licenses.Count(x => x.Status == "revoked");
        return View(visibleLicenses);
    }

    [HttpGet]
    public async Task<IActionResult> Download(Guid licenseId)
    {
        var state = await repository.GetLicenseDatabaseStateAsync(licenseId);
        if (state is null || state.AssignedUserId != CurrentUserId) return Forbid();
        var document = await crypto.GetDocumentAsync(licenseId);
        if (document is null) return NotFound();
        var json = LicenseValidator.Core.CanonicalJson.SerializeDocument(document);
        return File(System.Text.Encoding.UTF8.GetBytes(json), "application/vnd.pqlicense+json",
            $"{state.LicenseNumber}.pql");
    }

    [HttpGet]
    public async Task<IActionResult> DownloadTrustBundle(CancellationToken cancellationToken)
    {
        var trust = await crypto.GetTrustBundleAsync(cancellationToken);
        var json = CanonicalJson.SerializeTrustBundle(trust);
        return File(System.Text.Encoding.UTF8.GetBytes(json), "application/json", "cipher-trust-bundle.json");
    }

    [HttpGet]
    public async Task<IActionResult> DownloadRevocations(CancellationToken cancellationToken)
    {
        var package = await crypto.GetLatestRevocationPackageAsync(cancellationToken)
            ?? await crypto.GenerateRevocationPackageAsync(cancellationToken);
        var json = CanonicalJson.SerializeRevocationPackage(package);
        return File(System.Text.Encoding.UTF8.GetBytes(json), "application/json", "cipher-revocations.json");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Access(Guid licenseId)
        => await ValidateAndRedirectAsync(licenseId);

    [HttpGet("/license/{licenseNumber}")]
    public async Task<IActionResult> AccessLink(string licenseNumber)
    {
        var licenseId = await repository.GetAssignedLicenseIdByNumberAsync(licenseNumber, CurrentUserId);
        if (licenseId is null)
            return RedirectToAction("Index", "LicenseError", new { code = "NOT_ASSIGNED" });
        return await ValidateAndRedirectAsync(licenseId.Value);
    }

    private async Task<IActionResult> ValidateAndRedirectAsync(Guid licenseId)
    {
        var state = await repository.GetLicenseDatabaseStateAsync(licenseId);
        if (state is null || state.AssignedUserId != CurrentUserId) return Forbid();
        var document = await crypto.GetDocumentAsync(licenseId);
        if (document is null) return RedirectToAction("Index", "LicenseError", new { code = "NOT_FOUND" });
        var result = await crypto.ValidateOnlineAsync(new Models.ValidateLicenseRequest(document),
            HttpContext.Connection.RemoteIpAddress?.ToString());
        if (!result.Valid || string.IsNullOrWhiteSpace(result.RedirectUrl))
            return RedirectToAction("Index", "LicenseError", new { code = result.Code });
        return Uri.TryCreate(result.RedirectUrl, UriKind.Absolute, out _)
            ? Redirect(result.RedirectUrl)
            : LocalRedirect(result.RedirectUrl);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Activate(Guid assignmentId)
    {
        try
        {
            await repository.ActivateLicenseAsync(assignmentId, CurrentUserId, Request.Headers.UserAgent.ToString());
            TempData["Success"] = "Dispositivo activado correctamente.";
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Deactivate(Guid activationId)
    {
        await repository.DeactivateAsync(activationId, CurrentUserId);
        TempData["Success"] = "Dispositivo desactivado.";
        return RedirectToAction(nameof(Index));
    }
}
