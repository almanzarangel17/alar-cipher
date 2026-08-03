using Cipher.Licensing.Sdk;
using LicenseValidator.Core;

namespace LicenseValidator.Tests;

[Collection("crypto")]
public sealed class SdkOfflineTests(CryptoTestFixture fixture) : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "cipher-sdk-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task InstalledLicenseValidatesOfflineAndIsBoundToDevice()
    {
        Directory.CreateDirectory(_directory);
        var payload = fixture.Payload();
        var license = fixture.Provider.SignLicense(payload, fixture.Keys);
        var revocations = fixture.Provider.SignRevocations(new(1, 1, DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow.AddHours(24), []), fixture.Keys);
        var source = await WriteSourcesAsync(license, revocations);

        var client = CreateClient("DEVICE-A");
        await client.InstallLicenseAsync(source.License);
        await client.ImportTrustBundleAsync(source.Trust);
        await client.ImportRevocationsAsync(source.Revocations);

        var valid = await client.ValidateOfflineAsync();
        Assert.True(valid.IsValid);
        Assert.Equal("VALID", valid.Code);

        var copiedToAnotherDevice = CreateClient("DEVICE-B");
        var invalid = await copiedToAnotherDevice.ValidateOfflineAsync();
        Assert.False(invalid.IsValid);
        Assert.Equal("DEVICE_MISMATCH", invalid.Code);
    }

    [Fact]
    public async Task SignedOfflineRevocationBlocksInstalledLicense()
    {
        Directory.CreateDirectory(_directory);
        var payload = fixture.Payload();
        var license = fixture.Provider.SignLicense(payload, fixture.Keys);
        var revocations = fixture.Provider.SignRevocations(new(1, 2, DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow.AddHours(24), [payload.LicenseNumber]), fixture.Keys);
        var source = await WriteSourcesAsync(license, revocations);
        var client = CreateClient("DEVICE-A");
        await client.InstallLicenseAsync(source.License);
        await client.ImportTrustBundleAsync(source.Trust);
        await client.ImportRevocationsAsync(source.Revocations);

        var result = await client.ValidateOfflineAsync();
        Assert.False(result.IsValid);
        Assert.Equal("REVOKED", result.Code);
    }

    private CipherLicenseClient CreateClient(string device) => new(new CipherLicenseOptions
    {
        StorageDirectory = Path.Combine(_directory, "installed"),
        RequireRevocationPackage = true,
        RequireActivationReceipt = false
    }, deviceIdentity: new FixedDeviceIdentity(device));

    private async Task<(string License, string Trust, string Revocations)> WriteSourcesAsync(
        SignedLicenseDocument license, SignedRevocationPackage revocations)
    {
        var source = Path.Combine(_directory, "source");
        Directory.CreateDirectory(source);
        var licensePath = Path.Combine(source, "license.pql");
        var trustPath = Path.Combine(source, "trust.json");
        var revocationsPath = Path.Combine(source, "revocations.json");
        await File.WriteAllTextAsync(licensePath, CanonicalJson.SerializeDocument(license));
        await File.WriteAllTextAsync(trustPath, CanonicalJson.SerializeTrustBundle(fixture.Trust));
        await File.WriteAllTextAsync(revocationsPath, CanonicalJson.SerializeRevocationPackage(revocations));
        return (licensePath, trustPath, revocationsPath);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
    }

    private sealed class FixedDeviceIdentity(string value) : IDeviceIdentityProvider
    {
        public string GetDeviceFingerprint() => value;
    }
}
