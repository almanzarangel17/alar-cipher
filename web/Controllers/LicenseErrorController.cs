using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LicensePortal.Controllers;

[AllowAnonymous]
public sealed class LicenseErrorController : Controller
{
    public IActionResult Index(string code = "INVALID")
    {
        ViewBag.Code = code;
        ViewBag.CodeLabel = UiText.ValidationCode(code);
        ViewBag.Message = code switch
        {
            "EXPIRED" => "La licencia esta vencida.",
            "REVOKED" => "La licencia fue revocada.",
            "INVALID_SIGNATURE" or "INVALID_SIGNATURE_FORMAT" => "La firma digital de la licencia es invalida.",
            "MISSING_SIGNATURE" => "La licencia no contiene todas las firmas requeridas.",
            "NOT_ASSIGNED" => "La licencia no esta asignada a este usuario.",
            "UNSAFE_REDIRECT" => "El destino configurado no esta autorizado.",
            "NOT_FOUND" => "No se encontro la licencia solicitada.",
            "INACTIVE" => "La licencia no esta activa.",
            _ => "La licencia no pudo validarse."
        };
        return View();
    }
}
