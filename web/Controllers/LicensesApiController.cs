using System.Security.Claims;
using LicensePortal.Models;
using LicensePortal.Services;
using LicenseValidator.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace LicensePortal.Controllers;

[ApiController]
[Route("api/licenses")]
[EnableRateLimiting("license-api")]
public sealed class LicensesApiController(LicenseCryptoService crypto, LicenseRepository repository) : ControllerBase
{
    [AllowAnonymous]
    [HttpPost("validate")]
    public async Task<ActionResult<ValidateLicenseResponse>> Validate(ValidateLicenseRequest request,
        CancellationToken cancellationToken)
    {
        if (request?.License is null) return BadRequest();
        var result = await crypto.ValidateOnlineAsync(request,
            HttpContext.Connection.RemoteIpAddress?.ToString(), cancellationToken);
        return result.Valid ? Ok(result) : UnprocessableEntity(result);
    }

    [AllowAnonymous]
    [HttpGet("trust-bundle")]
    public async Task<ActionResult<TrustBundle>> TrustBundle(CancellationToken cancellationToken) =>
        Ok(await crypto.GetTrustBundleAsync(cancellationToken));

    [AllowAnonymous]
    [HttpGet("revocations/latest")]
    public async Task<ActionResult<SignedRevocationPackage>> LatestRevocations(CancellationToken cancellationToken)
    {
        var package = await crypto.GetLatestRevocationPackageAsync(cancellationToken);
        return package is null ? NotFound() : Ok(package);
    }

    [AllowAnonymous]
    [HttpPost("activate")]
    public async Task<ActionResult<SignedActivationReceipt>> Activate(ActivateDesktopLicenseRequest request,
        CancellationToken cancellationToken)
    {
        if (request?.License is null || string.IsNullOrWhiteSpace(request.DeviceFingerprint)) return BadRequest();
        try
        {
            return Ok(await crypto.ActivateDesktopAsync(request,
                HttpContext.Connection.RemoteIpAddress?.ToString(), cancellationToken));
        }
        catch (InvalidOperationException ex)
        {
            return UnprocessableEntity(new { code = "ACTIVATION_REJECTED", message = ex.Message });
        }
    }

    [Authorize]
    [HttpGet("{licenseId:guid}/document")]
    public async Task<ActionResult<SignedLicenseDocument>> Document(Guid licenseId, CancellationToken cancellationToken)
    {
        var state = await repository.GetLicenseDatabaseStateAsync(licenseId, cancellationToken);
        if (state is null) return NotFound();
        var currentUserId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        if (state.AssignedUserId != currentUserId && !User.IsInRole("administrator") && !User.IsInRole("license_manager"))
            return Forbid();
        var document = await crypto.GetDocumentAsync(licenseId, cancellationToken);
        return document is null ? NotFound() : Ok(document);
    }
}
