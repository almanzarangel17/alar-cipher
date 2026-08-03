using System.Text.Json;
using LicenseValidator.Core;

namespace Cipher.Licensing.Sdk;

internal sealed class CipherLicenseStore(string directory)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string _directory = Path.GetFullPath(directory);

    public string LicensePath => Path.Combine(_directory, "license.pql");
    public string TrustPath => Path.Combine(_directory, "trust-bundle.json");
    public string RevocationsPath => Path.Combine(_directory, "revocations.json");
    public string ActivationPath => Path.Combine(_directory, "activation.json");
    public string StatePath => Path.Combine(_directory, "state.json");

    public void EnsureDirectory() => Directory.CreateDirectory(_directory);

    public async Task<SignedLicenseDocument?> ReadLicenseAsync(CancellationToken cancellationToken) =>
        File.Exists(LicensePath)
            ? CanonicalJson.DeserializeDocument(await File.ReadAllTextAsync(LicensePath, cancellationToken))
            : null;

    public async Task<TrustBundle?> ReadTrustAsync(CancellationToken cancellationToken) =>
        File.Exists(TrustPath)
            ? CanonicalJson.DeserializeTrustBundle(await File.ReadAllTextAsync(TrustPath, cancellationToken))
            : null;

    public async Task<SignedRevocationPackage?> ReadRevocationsAsync(CancellationToken cancellationToken) =>
        File.Exists(RevocationsPath)
            ? CanonicalJson.DeserializeRevocationPackage(await File.ReadAllTextAsync(RevocationsPath, cancellationToken))
            : null;

    public async Task<CipherLocalState?> ReadStateAsync(CancellationToken cancellationToken) =>
        File.Exists(StatePath)
            ? JsonSerializer.Deserialize<CipherLocalState>(await File.ReadAllTextAsync(StatePath, cancellationToken), JsonOptions)
            : null;

    public async Task<SignedActivationReceipt?> ReadActivationAsync(CancellationToken cancellationToken) =>
        File.Exists(ActivationPath)
            ? CanonicalJson.DeserializeActivationReceipt(await File.ReadAllTextAsync(ActivationPath, cancellationToken))
            : null;

    public Task WriteLicenseAsync(SignedLicenseDocument value, CancellationToken cancellationToken) =>
        WriteAtomicAsync(LicensePath, CanonicalJson.SerializeDocument(value), cancellationToken);

    public Task WriteTrustAsync(TrustBundle value, CancellationToken cancellationToken) =>
        WriteAtomicAsync(TrustPath, CanonicalJson.SerializeTrustBundle(value), cancellationToken);

    public Task WriteRevocationsAsync(SignedRevocationPackage value, CancellationToken cancellationToken) =>
        WriteAtomicAsync(RevocationsPath, CanonicalJson.SerializeRevocationPackage(value), cancellationToken);

    public Task WriteStateAsync(CipherLocalState value, CancellationToken cancellationToken) =>
        WriteAtomicAsync(StatePath, JsonSerializer.Serialize(value, JsonOptions), cancellationToken);

    public Task WriteActivationAsync(SignedActivationReceipt value, CancellationToken cancellationToken) =>
        WriteAtomicAsync(ActivationPath, CanonicalJson.SerializeActivationReceipt(value), cancellationToken);

    private async Task WriteAtomicAsync(string path, string contents, CancellationToken cancellationToken)
    {
        EnsureDirectory();
        var temporary = path + ".tmp";
        await File.WriteAllTextAsync(temporary, contents, cancellationToken);
        File.Move(temporary, path, true);
    }
}

internal sealed record CipherLocalState(string LicenseNumber, string DeviceFingerprint, DateTimeOffset InstalledAt,
    DateTimeOffset? LastSynchronizedAt);
