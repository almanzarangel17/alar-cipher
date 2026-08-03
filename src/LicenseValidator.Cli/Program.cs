using System.Diagnostics;
using LicenseValidator.Core;

if (args.Length == 1 && string.Equals(args[0], "benchmark", StringComparison.OrdinalIgnoreCase))
    return RunBenchmark();

if (args.Length is < 2 or > 3)
{
    Console.Error.WriteLine("Uso:");
    Console.Error.WriteLine("  LicenseValidator.Cli <licencia.pql> <trust-bundle.json> [revocations.json]");
    Console.Error.WriteLine("  LicenseValidator.Cli benchmark");
    return 2;
}

try
{
    var document = CanonicalJson.DeserializeDocument(await File.ReadAllTextAsync(args[0]));
    var trust = CanonicalJson.DeserializeTrustBundle(await File.ReadAllTextAsync(args[1]));
    SignedRevocationPackage? revocations = args.Length == 3
        ? CanonicalJson.DeserializeRevocationPackage(await File.ReadAllTextAsync(args[2]))
        : null;
    var result = new OfflineLicenseValidator(new HybridSignatureProvider())
        .Validate(document, trust, revocations);
    Console.WriteLine($"{result.Code}: {result.Message}");
    return result.IsValid ? 0 : 1;
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
{
    Console.Error.WriteLine($"INVALID_FILE: {ex.Message}");
    return 2;
}

static int RunBenchmark()
{
    var crypto = new HybridSignatureProvider();
    var keyWatch = Stopwatch.StartNew();
    var keys = new[] { crypto.GenerateEcdsaKey("bench-ecdsa"), crypto.GenerateMlDsaKey("bench-mldsa") };
    keyWatch.Stop();
    var now = DateTimeOffset.UtcNow;
    var payload = new LicensePayload(1, Guid.NewGuid(), "BENCHMARK", "Benchmark local", Guid.NewGuid(), Guid.NewGuid(),
        "PQ-SUITE", "STANDARD", now, now, now.AddYears(1), 3, [new("core", null)], "/app");
    var trust = new TrustBundle(1, now, keys.Select(x =>
        new TrustedPublicKey(x.Algorithm, x.KeyId, Convert.ToBase64String(x.PublicKey))).ToArray());
    var validator = new OfflineLicenseValidator(crypto);

    var signWatch = Stopwatch.StartNew();
    SignedLicenseDocument? document = null;
    for (var i = 0; i < 25; i++) document = crypto.SignLicense(payload, keys);
    signWatch.Stop();
    var verifyWatch = Stopwatch.StartNew();
    for (var i = 0; i < 100; i++)
        if (!validator.Validate(document!, trust, now: now).IsValid) return 1;
    verifyWatch.Stop();

    Console.WriteLine("Algoritmo       Pública  Privada  Firma");
    foreach (var key in keys)
    {
        var signature = document!.Signatures.Single(x => x.Algorithm == key.Algorithm);
        Console.WriteLine($"{key.Algorithm,-15} {key.PublicKey.Length,7}  {key.PrivateKey.Length,7}  {Convert.FromBase64String(signature.ValueBase64).Length,5} bytes");
    }
    Console.WriteLine($"Generación de claves: {keyWatch.Elapsed.TotalMilliseconds:F2} ms");
    Console.WriteLine($"Firma híbrida media: {signWatch.Elapsed.TotalMilliseconds / 25:F2} ms");
    Console.WriteLine($"Validación híbrida media: {verifyWatch.Elapsed.TotalMilliseconds / 100:F2} ms");
    return 0;
}
