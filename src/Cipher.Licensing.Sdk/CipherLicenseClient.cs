using System.Net.Http.Json;
using System.Text.Json;
using LicenseValidator.Core;

namespace Cipher.Licensing.Sdk;

public sealed class CipherLicenseClient
{
    private readonly CipherLicenseOptions _options;
    private readonly CipherLicenseStore _store;
    private readonly IDeviceIdentityProvider _deviceIdentity;
    private readonly OfflineLicenseValidator _validator;
    private readonly HttpClient _httpClient;

    public CipherLicenseClient(CipherLicenseOptions options, HttpClient? httpClient = null,
        IDeviceIdentityProvider? deviceIdentity = null)
    {
        _options = options;
        _store = new(options.StorageDirectory);
        _deviceIdentity = deviceIdentity ?? new DefaultDeviceIdentityProvider();
        _validator = new(new HybridSignatureProvider());
        _httpClient = httpClient ?? new HttpClient();
        if (options.ServerBaseUri is not null) _httpClient.BaseAddress = options.ServerBaseUri;
        _store.EnsureDirectory();
    }

    public async Task InstallLicenseAsync(string licenseFile, CancellationToken cancellationToken = default)
    {
        var document = CanonicalJson.DeserializeDocument(await File.ReadAllTextAsync(licenseFile, cancellationToken));
        var state = new CipherLocalState(document.Payload.LicenseNumber, _deviceIdentity.GetDeviceFingerprint(),
            DateTimeOffset.UtcNow, null);
        await _store.WriteLicenseAsync(document, cancellationToken);
        await _store.WriteStateAsync(state, cancellationToken);
    }

    public async Task ImportTrustBundleAsync(string file, CancellationToken cancellationToken = default) =>
        await _store.WriteTrustAsync(
            CanonicalJson.DeserializeTrustBundle(await File.ReadAllTextAsync(file, cancellationToken)), cancellationToken);

    public async Task ImportRevocationsAsync(string file, CancellationToken cancellationToken = default) =>
        await _store.WriteRevocationsAsync(
            CanonicalJson.DeserializeRevocationPackage(await File.ReadAllTextAsync(file, cancellationToken)), cancellationToken);

    public async Task<CipherValidationResult> ValidateOfflineAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var document = await _store.ReadLicenseAsync(cancellationToken);
            if (document is null) return Invalid("LICENSE_NOT_INSTALLED", "No hay una licencia instalada.");
            var trust = await _store.ReadTrustAsync(cancellationToken);
            if (trust is null) return Invalid("TRUST_BUNDLE_REQUIRED", "Falta el paquete de claves públicas.", document);
            var revocations = await _store.ReadRevocationsAsync(cancellationToken);
            if (_options.RequireRevocationPackage && revocations is null)
                return Invalid("REVOCATION_PACKAGE_REQUIRED", "Falta el paquete de revocaciones.", document);
            var state = await _store.ReadStateAsync(cancellationToken);
            if (state is null || state.LicenseNumber != document.Payload.LicenseNumber)
                return Invalid("LOCAL_STATE_INVALID", "El estado local de la licencia no es válido.", document);
            if (!string.Equals(state.DeviceFingerprint, _deviceIdentity.GetDeviceFingerprint(), StringComparison.Ordinal))
                return Invalid("DEVICE_MISMATCH", "La licencia fue instalada en otro dispositivo.", document);

            var activation = await _store.ReadActivationAsync(cancellationToken);
            if (_options.RequireActivationReceipt && activation is null)
                return Invalid("ACTIVATION_REQUIRED", "La licencia necesita activarse con el servidor.", document);
            if (activation is not null)
            {
                var activationResult = _validator.ValidateActivationReceipt(activation, document, trust,
                    _deviceIdentity.GetDeviceFingerprint());
                if (!activationResult.IsValid)
                    return new(false, activationResult.Code, activationResult.Message, "offline",
                        document.Payload.LicenseNumber, document.Payload.DisplayName,
                        document.Payload.ProductCode, document.Payload.PlanCode,
                        document.Payload.ExpiresAt, state.LastSynchronizedAt, document.Payload.RedirectTemplate);
            }

            var result = _validator.Validate(document, trust, revocations);
            return new(result.IsValid, result.Code, result.Message, "offline", document.Payload.LicenseNumber,
                document.Payload.DisplayName, document.Payload.ProductCode, document.Payload.PlanCode, document.Payload.ExpiresAt,
                state.LastSynchronizedAt, document.Payload.RedirectTemplate);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            return Invalid("LOCAL_DATA_INVALID", $"No se pudieron leer los datos locales: {ex.Message}");
        }
    }

    public async Task<CipherSynchronizationResult> SynchronizeAsync(CancellationToken cancellationToken = default)
    {
        if (_options.ServerBaseUri is null && _httpClient.BaseAddress is null)
            return new(false, "No hay un servidor configurado.", null);
        try
        {
            var trust = await _httpClient.GetFromJsonAsync<TrustBundle>("api/licenses/trust-bundle", cancellationToken)
                ?? throw new InvalidDataException("El servidor no devolvió las claves públicas.");
            var revocations = await _httpClient.GetFromJsonAsync<SignedRevocationPackage>(
                "api/licenses/revocations/latest", cancellationToken)
                ?? throw new InvalidDataException("El servidor no devolvió las revocaciones.");
            var revocationVerification = _validator.VerifyHybrid(CanonicalJson.SerializeRevocationPayload(revocations.Payload),
                revocations.Signatures, trust);
            if (!revocationVerification.IsValid)
                return new(false, revocationVerification.Message, null);

            await _store.WriteTrustAsync(trust, cancellationToken);
            await _store.WriteRevocationsAsync(revocations, cancellationToken);
            var now = DateTimeOffset.UtcNow;
            CipherValidationResult? online = null;
            var document = await _store.ReadLicenseAsync(cancellationToken);
            if (document is not null)
            {
                var response = await _httpClient.PostAsJsonAsync("api/licenses/activate", new
                {
                    license = document,
                    deviceFingerprint = _deviceIdentity.GetDeviceFingerprint(),
                    deviceName = Environment.MachineName,
                    platform = Environment.OSVersion.Platform.ToString()
                }, cancellationToken);
                if (!response.IsSuccessStatusCode)
                    return new(false, $"El servidor rechazó la activación ({(int)response.StatusCode}).", null);
                var receipt = await response.Content.ReadFromJsonAsync<SignedActivationReceipt>(cancellationToken: cancellationToken)
                    ?? throw new InvalidDataException("El servidor no devolvió el recibo de activación.");
                var receiptValidation = _validator.ValidateActivationReceipt(receipt, document, trust,
                    _deviceIdentity.GetDeviceFingerprint());
                if (!receiptValidation.IsValid) return new(false, receiptValidation.Message, null);
                await _store.WriteActivationAsync(receipt, cancellationToken);
                online = new(true, "VALID", "Licencia activada y validada.", "online",
                    document.Payload.LicenseNumber, document.Payload.DisplayName,
                    document.Payload.ProductCode, document.Payload.PlanCode,
                    document.Payload.ExpiresAt, now, document.Payload.RedirectTemplate);
            }
            var state = await _store.ReadStateAsync(cancellationToken);
            if (state is not null) await _store.WriteStateAsync(state with { LastSynchronizedAt = now }, cancellationToken);
            return new(true, "Sincronización completada.", now, online);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or JsonException)
        {
            return new(false, $"No fue posible sincronizar: {ex.Message}", null);
        }
    }

    public async Task<string?> GetInstalledLicenseNumberAsync(CancellationToken cancellationToken = default) =>
        (await _store.ReadLicenseAsync(cancellationToken))?.Payload.LicenseNumber;

    public async Task<string?> GetInstalledProtectedTargetAsync(CancellationToken cancellationToken = default) =>
        (await _store.ReadLicenseAsync(cancellationToken))?.Payload.RedirectTemplate;

    private static CipherValidationResult Invalid(string code, string message, SignedLicenseDocument? document = null) =>
        new(false, code, message, "offline", document?.Payload.LicenseNumber, document?.Payload.DisplayName,
            document?.Payload.ProductCode,
            document?.Payload.PlanCode, document?.Payload.ExpiresAt, null, document?.Payload.RedirectTemplate);

}
