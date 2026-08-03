namespace LicenseValidator.Core;

//Este es el contenido que se firma: numero de licencia, cliente, usuario asignado,
//producto, plan, vencimiento, dispositivos, apodo y destino.
public static class LicenseAlgorithms
{
    public const string EcdsaP256 = "ECDSA_P256";
    public const string MlDsa65 = "ML_DSA_65";
    public static readonly string[] RequiredHybridAlgorithms = [EcdsaP256, MlDsa65];
}

public sealed record LicenseFeature(string Code, int? Limit);

public sealed record LicensePayload(
    int SchemaVersion,
    Guid LicenseId,
    string LicenseNumber,
    string? DisplayName,
    Guid CustomerId,
    Guid AssignedUserId,
    string ProductCode,
    string PlanCode,
    DateTimeOffset IssuedAt,
    DateTimeOffset NotBefore,
    DateTimeOffset? ExpiresAt,
    int MaxDevices,
    IReadOnlyList<LicenseFeature> Features,
    string? RedirectTemplate);

public sealed record LicenseSignature(string Algorithm, string KeyId, string ValueBase64);

public sealed record SignedLicenseDocument(
    LicensePayload Payload,
    IReadOnlyList<LicenseSignature> Signatures);

public sealed record TrustedPublicKey(string Algorithm, string KeyId, string PublicKeyBase64);

public sealed record TrustBundle(
    int SchemaVersion,
    DateTimeOffset GeneratedAt,
    IReadOnlyList<TrustedPublicKey> Keys);

public sealed record RevocationPayload(
    int SchemaVersion,
    long SequenceNumber,
    DateTimeOffset GeneratedAt,
    DateTimeOffset ValidUntil,
    IReadOnlyList<string> RevokedLicenseNumbers);

public sealed record SignedRevocationPackage(
    RevocationPayload Payload,
    IReadOnlyList<LicenseSignature> Signatures);

public sealed record ActivationReceiptPayload(
    int SchemaVersion,
    Guid LicenseId,
    string LicenseNumber,
    string DeviceFingerprint,
    DateTimeOffset IssuedAt,
    DateTimeOffset ValidUntil);

public sealed record SignedActivationReceipt(
    ActivationReceiptPayload Payload,
    IReadOnlyList<LicenseSignature> Signatures);

public sealed record HybridPrivateKey(
    string Algorithm,
    string KeyId,
    byte[] PrivateKey,
    byte[] PublicKey);

public sealed record LicenseValidationResult(bool IsValid, string Code, string Message)
{
    public static LicenseValidationResult Valid() => new(true, "VALID", "Licencia válida.");
    public static LicenseValidationResult Invalid(string code, string message) => new(false, code, message);
}
