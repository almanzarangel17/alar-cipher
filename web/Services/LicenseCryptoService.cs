using System.Security.Cryptography;
using LicensePortal.Models;
using LicenseValidator.Core;

namespace LicensePortal.Services;
//Aqui el backend toma una licencia creada por el administrador, la firma y la deja lista para el cliente.
public sealed class LicenseCryptoService(
    LicenseRepository repository,
    LocalKeyVault keyVault,
    HybridSignatureProvider signatures,
    OfflineLicenseValidator offlineValidator,
    RedirectPolicy redirects)
{
    private static readonly SemaphoreSlim RevocationGate = new(1, 1);

    public async Task EnsureSigningKeysAsync(CancellationToken cancellationToken = default)
    {
        var existing = await repository.GetActiveSigningKeysAsync(cancellationToken);
        foreach (var algorithm in LicenseAlgorithms.RequiredHybridAlgorithms)
        {
            if (existing.Any(x => x.Algorithm == algorithm)) continue;
            var keyId = $"{algorithm.ToLowerInvariant()}-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid():N}";
            var key = algorithm == LicenseAlgorithms.EcdsaP256
                ? signatures.GenerateEcdsaKey(keyId)
                : signatures.GenerateMlDsaKey(keyId);
            var reference = await keyVault.SaveAsync(key.KeyId, key.PrivateKey, cancellationToken);
            await repository.InsertSigningKeyAsync(key.Algorithm, key.KeyId, key.PublicKey, reference, cancellationToken);
        }
    }

    public async Task<SignedLicenseDocument> SignAndActivateAsync(LicensePayload payload,
        CancellationToken cancellationToken = default)
    {
        var keys = await LoadPrivateKeysAsync(cancellationToken);
        var document = signatures.SignLicense(payload, keys);
        await repository.PersistLicenseSignaturesAsync(document, cancellationToken);
        return document;
    }

    public async Task SignPendingLicensesAsync(CancellationToken cancellationToken = default)
    {
        foreach (var payload in await repository.GetUnsignedLicensePayloadsAsync(cancellationToken))
            await SignAndActivateAsync(payload, cancellationToken);
    }

    public async Task<TrustBundle> GetTrustBundleAsync(CancellationToken cancellationToken = default)
    {
        var keys = await repository.GetActiveSigningKeysAsync(cancellationToken);
        return new(1, DateTimeOffset.UtcNow, keys.Select(x =>
            new TrustedPublicKey(x.Algorithm, x.KeyIdentifier, Convert.ToBase64String(x.PublicKey))).ToArray());
    }

    public Task<SignedLicenseDocument?> GetDocumentAsync(Guid licenseId, CancellationToken cancellationToken = default) =>
        repository.GetSignedLicenseDocumentAsync(licenseId, cancellationToken);

    public async Task<ValidateLicenseResponse> ValidateOnlineAsync(ValidateLicenseRequest request,
        string? ipAddress, CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var trust = await GetTrustBundleAsync(cancellationToken);
        var cryptoResult = offlineValidator.Validate(request.License, trust, null, now);
        if (!cryptoResult.IsValid)
        {
            await repository.RecordValidationAsync(request.License.Payload.LicenseId, request.License.Payload.AssignedUserId,
                false, cryptoResult.Code, ipAddress, cancellationToken);
            return new(false, cryptoResult.Code, cryptoResult.Message, null, now);
        }

        var state = await repository.GetLicenseDatabaseStateAsync(request.License.Payload.LicenseId, cancellationToken);
        LicenseValidationResult result;
        if (state is null || state.LicenseNumber != request.License.Payload.LicenseNumber)
            result = LicenseValidationResult.Invalid("NOT_FOUND", "La licencia no existe.");
        else if (state.AssignedUserId != request.License.Payload.AssignedUserId)
            result = LicenseValidationResult.Invalid("NOT_ASSIGNED", "La licencia no está asignada a este usuario.");
        else if (state.Status == "revoked")
            result = LicenseValidationResult.Invalid("REVOKED", "La licencia fue revocada.");
        else if (state.Status == "expired" || state.ExpiresAt is not null && state.ExpiresAt <= DateTime.UtcNow)
            result = LicenseValidationResult.Invalid("EXPIRED", "La licencia está vencida.");
        else if (state.Status != "active")
            result = LicenseValidationResult.Invalid("INACTIVE", "La licencia no está activa.");
        else
            result = LicenseValidationResult.Valid();

        var redirect = result.IsValid ? redirects.Resolve(state?.RedirectTemplate, request.License.Payload) : null;
        if (result.IsValid && state?.RedirectTemplate is not null && redirect is null)
            result = LicenseValidationResult.Invalid("UNSAFE_REDIRECT", "La redirección configurada no está autorizada.");

        await repository.RecordValidationAsync(request.License.Payload.LicenseId,
            request.License.Payload.AssignedUserId, result.IsValid, result.Code, ipAddress, cancellationToken);
        return new(result.IsValid, result.Code, result.Message, result.IsValid ? redirect : null, now);
    }

    public async Task<SignedRevocationPackage> GenerateRevocationPackageAsync(
        CancellationToken cancellationToken = default)
    {
        await RevocationGate.WaitAsync(cancellationToken);
        try
        {
            var sequence = await repository.GetNextRevocationSequenceAsync(cancellationToken);
            var now = DateTimeOffset.UtcNow;
            var payload = new RevocationPayload(1, sequence, now, now.AddHours(24),
                await repository.GetRevokedLicenseNumbersAsync(cancellationToken));
            var package = signatures.SignRevocations(payload, await LoadPrivateKeysAsync(cancellationToken));
            await repository.PersistRevocationPackageAsync(package, cancellationToken);
            return package;
        }
        finally { RevocationGate.Release(); }
    }

    public Task<SignedRevocationPackage?> GetLatestRevocationPackageAsync(
        CancellationToken cancellationToken = default) => repository.GetLatestRevocationPackageAsync(cancellationToken);

    public async Task<SignedActivationReceipt> ActivateDesktopAsync(ActivateDesktopLicenseRequest request,
        string? ipAddress, CancellationToken cancellationToken = default)
    {
        var validation = await ValidateOnlineAsync(new ValidateLicenseRequest(request.License,
            request.DeviceFingerprint), ipAddress, cancellationToken);
        if (!validation.Valid) throw new InvalidOperationException(validation.Message);
        await repository.ActivateDesktopDeviceAsync(request.License.Payload, request.DeviceFingerprint,
            request.DeviceName, request.Platform, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var validUntil = now.AddHours(24);
        if (request.License.Payload.ExpiresAt is not null && request.License.Payload.ExpiresAt < validUntil)
            validUntil = request.License.Payload.ExpiresAt.Value;
        var payload = new ActivationReceiptPayload(1, request.License.Payload.LicenseId,
            request.License.Payload.LicenseNumber, request.DeviceFingerprint, now, validUntil);
        return signatures.SignActivationReceipt(payload, await LoadPrivateKeysAsync(cancellationToken));
    }

    private async Task<IReadOnlyList<HybridPrivateKey>> LoadPrivateKeysAsync(CancellationToken cancellationToken)
    {
        var records = await repository.GetActiveSigningKeysAsync(cancellationToken);
        var keys = new List<HybridPrivateKey>();
        foreach (var algorithm in LicenseAlgorithms.RequiredHybridAlgorithms)
        {
            var record = records.FirstOrDefault(x => x.Algorithm == algorithm)
                ?? throw new InvalidOperationException($"No existe una clave activa para {algorithm}.");
            keys.Add(new(record.Algorithm, record.KeyIdentifier,
                await keyVault.LoadAsync(record.PrivateKeyVaultReference, cancellationToken), record.PublicKey));
        }
        return keys;
    }
}
