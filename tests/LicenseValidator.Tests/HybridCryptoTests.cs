using System.Collections.Concurrent;
using System.Diagnostics;
using LicenseValidator.Core;

namespace LicenseValidator.Tests;

[Collection("crypto")]
public sealed class HybridCryptoTests(CryptoTestFixture fixture)
{
    private readonly OfflineLicenseValidator _validator = new(fixture.Provider);

    [Fact]
    public void HybridSignaturesRoundTrip()
    {
        var document = fixture.Provider.SignLicense(fixture.Payload(), fixture.Keys);
        var result = _validator.Validate(document, fixture.Trust);
        Assert.True(result.IsValid, result.Message);
        Assert.Contains(document.Signatures, x => x.Algorithm == LicenseAlgorithms.EcdsaP256);
        Assert.Contains(document.Signatures, x => x.Algorithm == LicenseAlgorithms.MlDsa65);
    }

    [Fact]
    public void TamperedPayloadIsRejected()
    {
        var document = fixture.Provider.SignLicense(fixture.Payload(), fixture.Keys);
        var tampered = document with { Payload = document.Payload with { MaxDevices = 999 } };
        var result = _validator.Validate(tampered, fixture.Trust);
        Assert.False(result.IsValid);
        Assert.Equal("INVALID_SIGNATURE", result.Code);
    }

    [Fact]
    public void MissingPostQuantumSignatureIsRejected()
    {
        var document = fixture.Provider.SignLicense(fixture.Payload(), fixture.Keys);
        var incomplete = document with
        {
            Signatures = document.Signatures.Where(x => x.Algorithm != LicenseAlgorithms.MlDsa65).ToArray()
        };
        var result = _validator.Validate(incomplete, fixture.Trust);
        Assert.False(result.IsValid);
        Assert.Equal("MISSING_SIGNATURE", result.Code);
    }

    [Fact]
    public void ExpiredLicenseIsRejected()
    {
        var document = fixture.Provider.SignLicense(fixture.Payload(DateTimeOffset.UtcNow.AddMinutes(-1)), fixture.Keys);
        var result = _validator.Validate(document, fixture.Trust);
        Assert.False(result.IsValid);
        Assert.Equal("EXPIRED", result.Code);
    }

    [Fact]
    public void SignedOfflineRevocationIsEnforced()
    {
        var document = fixture.Provider.SignLicense(fixture.Payload(), fixture.Keys);
        var now = DateTimeOffset.UtcNow;
        var revocation = fixture.Provider.SignRevocations(new(1, 1, now, now.AddHours(24),
            [document.Payload.LicenseNumber]), fixture.Keys);
        var result = _validator.Validate(document, fixture.Trust, revocation, now);
        Assert.False(result.IsValid);
        Assert.Equal("REVOKED", result.Code);
    }

    [Fact]
    public void CanonicalPayloadIgnoresFeatureInputOrder()
    {
        var payload = fixture.Payload();
        var reversed = payload with { Features = payload.Features.Reverse().ToArray() };
        Assert.Equal(CanonicalJson.SerializeLicensePayload(payload), CanonicalJson.SerializeLicensePayload(reversed));
    }

    [Fact]
    public void LicenseFileSerializationRoundTrips()
    {
        var document = fixture.Provider.SignLicense(fixture.Payload(), fixture.Keys);
        var restored = CanonicalJson.DeserializeDocument(CanonicalJson.SerializeDocument(document));
        var result = _validator.Validate(restored, fixture.Trust);
        Assert.True(result.IsValid, result.Message);
    }

    [Fact]
    public void SignedActivationReceiptIsBoundToLicenseAndDevice()
    {
        var document = fixture.Provider.SignLicense(fixture.Payload(), fixture.Keys);
        var now = DateTimeOffset.UtcNow;
        var receipt = fixture.Provider.SignActivationReceipt(new(1, document.Payload.LicenseId,
            document.Payload.LicenseNumber, "DEVICE-A", now, now.AddHours(24)), fixture.Keys);

        Assert.True(_validator.ValidateActivationReceipt(receipt, document, fixture.Trust, "DEVICE-A", now).IsValid);
        var wrongDevice = _validator.ValidateActivationReceipt(receipt, document, fixture.Trust, "DEVICE-B", now);
        Assert.False(wrongDevice.IsValid);
        Assert.Equal("DEVICE_MISMATCH", wrongDevice.Code);
    }

    [Fact]
    public async Task VerificationIsSafeUnderConcurrency()
    {
        var document = fixture.Provider.SignLicense(fixture.Payload(), fixture.Keys);
        var results = new ConcurrentBag<bool>();
        await Parallel.ForEachAsync(Enumerable.Range(0, 32), async (_, _) =>
        {
            await Task.Yield();
            results.Add(_validator.Validate(document, fixture.Trust).IsValid);
        });
        Assert.Equal(32, results.Count);
        Assert.All(results, Assert.True);
    }

    [Fact]
    public void HybridSigningAndVerificationMeetDevelopmentBudget()
    {
        var payload = fixture.Payload();
        var watch = Stopwatch.StartNew();
        var document = fixture.Provider.SignLicense(payload, fixture.Keys);
        watch.Stop();
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"Firma: {watch.Elapsed}");

        watch.Restart();
        var result = _validator.Validate(document, fixture.Trust);
        watch.Stop();
        Assert.True(result.IsValid);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"Verificación: {watch.Elapsed}");
    }
}
