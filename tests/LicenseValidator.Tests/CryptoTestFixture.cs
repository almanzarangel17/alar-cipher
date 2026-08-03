using LicenseValidator.Core;

namespace LicenseValidator.Tests;

public sealed class CryptoTestFixture
{
    public HybridSignatureProvider Provider { get; } = new();
    public IReadOnlyList<HybridPrivateKey> Keys { get; }
    public TrustBundle Trust { get; }

    public CryptoTestFixture()
    {
        Keys =
        [
            Provider.GenerateEcdsaKey("test-ecdsa"),
            Provider.GenerateMlDsaKey("test-mldsa")
        ];
        Trust = new(1, DateTimeOffset.UtcNow, Keys.Select(x =>
            new TrustedPublicKey(x.Algorithm, x.KeyId, Convert.ToBase64String(x.PublicKey))).ToArray());
    }

    public LicensePayload Payload(DateTimeOffset? expiresAt = null) => new(
        1, Guid.NewGuid(), $"TEST-{Guid.NewGuid():N}", "Licencia de prueba", Guid.NewGuid(), Guid.NewGuid(),
        "PQ-SUITE", "STANDARD", DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(-1),
        expiresAt ?? DateTimeOffset.UtcNow.AddDays(30), 3,
        [new("export", 10), new("dashboard", null)], "/Portal/Index");
}

[CollectionDefinition("crypto")]
public sealed class CryptoCollection : ICollectionFixture<CryptoTestFixture>;
