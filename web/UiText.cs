namespace LicensePortal;

public static class UiText
{
    public static string LicenseStatus(string? status) => status?.ToLowerInvariant() switch
    {
        "draft" => "Borrador",
        "active" => "Activa",
        "suspended" => "Suspendida",
        "expired" => "Vencida",
        "revoked" => "Revocada",
        _ => "Desconocido"
    };

    public static string ValidationCode(string? code) => code?.ToUpperInvariant() switch
    {
        "EXPIRED" => "Licencia vencida",
        "REVOKED" => "Licencia revocada",
        "INACTIVE" => "Licencia inactiva",
        "NOT_ASSIGNED" => "Licencia no asignada",
        "NOT_FOUND" => "Licencia no encontrada",
        "INVALID_SIGNATURE" or "INVALID_SIGNATURE_FORMAT" => "Firma invalida",
        "MISSING_SIGNATURE" => "Firma incompleta",
        "UNSAFE_REDIRECT" => "Destino no permitido",
        _ => "Licencia invalida"
    };
}
