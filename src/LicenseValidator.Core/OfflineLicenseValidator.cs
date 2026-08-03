using System.Security.Cryptography;
namespace LicenseValidator.Core;
//Este validador permite que la app desktop no dependa del servidor para saber si una licencia es confiable.
/*Muestra validaciones:
expiracion
revocacion
firma
estado
*/
public sealed class OfflineLicenseValidator(HybridSignatureProvider signatures)
{
    public LicenseValidationResult Validate(
        SignedLicenseDocument document,
        TrustBundle trustBundle,
        SignedRevocationPackage? revocations = null,
        DateTimeOffset? now = null)
    {
        var current = (now ?? DateTimeOffset.UtcNow).ToUniversalTime();
        var payload = document.Payload;
        if (payload.SchemaVersion != 1)
            return LicenseValidationResult.Invalid("UNSUPPORTED_SCHEMA", "Versión de licencia no soportada.");
        if (payload.NotBefore > current)
            return LicenseValidationResult.Invalid("NOT_YET_VALID", "La licencia todavía no está vigente.");
        if (payload.ExpiresAt is not null && payload.ExpiresAt <= current)
            return LicenseValidationResult.Invalid("EXPIRED", "La licencia está vencida.");

        var signatureResult = VerifyHybrid(
            CanonicalJson.SerializeLicensePayload(payload), document.Signatures, trustBundle);
        if (!signatureResult.IsValid) return signatureResult;

        if (revocations is not null)
        {
            if (revocations.Payload.ValidUntil < current)
                return LicenseValidationResult.Invalid("REVOCATION_PACKAGE_EXPIRED", "La lista de revocación necesita actualizarse.");
            var revocationSignatureResult = VerifyHybrid(
                CanonicalJson.SerializeRevocationPayload(revocations.Payload), revocations.Signatures, trustBundle);
            if (!revocationSignatureResult.IsValid)
                return LicenseValidationResult.Invalid("INVALID_REVOCATION_SIGNATURE", "La lista de revocación no es auténtica.");
            if (revocations.Payload.RevokedLicenseNumbers.Contains(payload.LicenseNumber, StringComparer.Ordinal))
                return LicenseValidationResult.Invalid("REVOKED", "La licencia fue revocada.");
        }

        return LicenseValidationResult.Valid();
    }

    public LicenseValidationResult VerifyHybrid(
        byte[] data,
        IReadOnlyList<LicenseSignature> documentSignatures,
        TrustBundle trustBundle)
    {
        foreach (var algorithm in LicenseAlgorithms.RequiredHybridAlgorithms)
        {
            var matchingSignatures = documentSignatures.Where(x => x.Algorithm == algorithm).ToArray();
            if (matchingSignatures.Length == 0)
                return LicenseValidationResult.Invalid("MISSING_SIGNATURE", $"Falta la firma requerida {algorithm}.");
            if (matchingSignatures.Length > 1)
                return LicenseValidationResult.Invalid("DUPLICATE_SIGNATURE", $"Hay más de una firma {algorithm}.");
            var signature = matchingSignatures[0];
            var trustedKey = trustBundle.Keys.SingleOrDefault(x =>
                x.Algorithm == algorithm && x.KeyId == signature.KeyId);
            if (trustedKey is null)
                return LicenseValidationResult.Invalid("UNTRUSTED_KEY", $"La clave {signature.KeyId} no es confiable.");
            try
            {
                var valid = signatures.Verify(algorithm, Convert.FromBase64String(trustedKey.PublicKeyBase64),
                    data, Convert.FromBase64String(signature.ValueBase64));
                if (!valid)
                    return LicenseValidationResult.Invalid("INVALID_SIGNATURE", $"La firma {algorithm} no es válida.");
            }
            catch (Exception ex) when (ex is FormatException or CryptographicException or ArgumentException)
            {
                return LicenseValidationResult.Invalid("INVALID_SIGNATURE_FORMAT", "La firma o la clave tiene un formato inválido.");
            }
        }
        return LicenseValidationResult.Valid();
    }

    public LicenseValidationResult ValidateActivationReceipt(SignedActivationReceipt receipt,
        SignedLicenseDocument license, TrustBundle trustBundle, string deviceFingerprint,
        DateTimeOffset? now = null)
    {
        var current = (now ?? DateTimeOffset.UtcNow).ToUniversalTime();
        if (receipt.Payload.SchemaVersion != 1)
            return LicenseValidationResult.Invalid("UNSUPPORTED_ACTIVATION_SCHEMA", "Versión de activación no soportada.");
        if (receipt.Payload.LicenseId != license.Payload.LicenseId ||
            receipt.Payload.LicenseNumber != license.Payload.LicenseNumber)
            return LicenseValidationResult.Invalid("ACTIVATION_LICENSE_MISMATCH", "La activación no corresponde a esta licencia.");
        if (!string.Equals(receipt.Payload.DeviceFingerprint, deviceFingerprint, StringComparison.Ordinal))
            return LicenseValidationResult.Invalid("DEVICE_MISMATCH", "La activación corresponde a otro dispositivo.");
        if (receipt.Payload.ValidUntil <= current)
            return LicenseValidationResult.Invalid("ACTIVATION_EXPIRED", "La activación offline necesita renovarse.");
        return VerifyHybrid(CanonicalJson.SerializeActivationReceiptPayload(receipt.Payload),
            receipt.Signatures, trustBundle);
    }
}
