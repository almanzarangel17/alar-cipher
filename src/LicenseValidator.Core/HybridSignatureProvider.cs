using System.Security.Cryptography;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;

namespace LicenseValidator.Core;
//Aqui se centraliza la firma hibrida.
//El sistema exige los algoritmos requeridos y valida que las firmas coincidan con el payload.
public sealed class HybridSignatureProvider
{
    public HybridPrivateKey GenerateEcdsaKey(string keyId)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return new(LicenseAlgorithms.EcdsaP256, keyId, key.ExportPkcs8PrivateKey(), key.ExportSubjectPublicKeyInfo());
    }

    public HybridPrivateKey GenerateMlDsaKey(string keyId)
    {
        var generator = new MLDsaKeyPairGenerator();
        generator.Init(new MLDsaKeyGenerationParameters(new SecureRandom(), MLDsaParameters.ml_dsa_65));
        var pair = generator.GenerateKeyPair();
        return new(LicenseAlgorithms.MlDsa65, keyId,
            ((MLDsaPrivateKeyParameters)pair.Private).GetEncoded(),
            ((MLDsaPublicKeyParameters)pair.Public).GetEncoded());
    }

    public byte[] Sign(string algorithm, byte[] privateKey, ReadOnlySpan<byte> data) => algorithm switch
    {
        LicenseAlgorithms.EcdsaP256 => SignEcdsa(privateKey, data),
        LicenseAlgorithms.MlDsa65 => SignMlDsa(privateKey, data),
        _ => throw new NotSupportedException($"Algoritmo no soportado: {algorithm}")
    };

    public bool Verify(string algorithm, byte[] publicKey, ReadOnlySpan<byte> data, byte[] signature) => algorithm switch
    {
        LicenseAlgorithms.EcdsaP256 => VerifyEcdsa(publicKey, data, signature),
        LicenseAlgorithms.MlDsa65 => VerifyMlDsa(publicKey, data, signature),
        _ => false
    };

    public SignedLicenseDocument SignLicense(LicensePayload payload, IEnumerable<HybridPrivateKey> keys)
    {
        var data = CanonicalJson.SerializeLicensePayload(payload);
        var signatures = keys
            .OrderBy(x => x.Algorithm, StringComparer.Ordinal)
            .Select(key => new LicenseSignature(key.Algorithm, key.KeyId,
                Convert.ToBase64String(Sign(key.Algorithm, key.PrivateKey, data))))
            .ToArray();
        EnsureHybrid(signatures.Select(x => x.Algorithm));
        return new(payload, signatures);
    }

    public SignedRevocationPackage SignRevocations(RevocationPayload payload, IEnumerable<HybridPrivateKey> keys)
    {
        var data = CanonicalJson.SerializeRevocationPayload(payload);
        var signatures = keys
            .OrderBy(x => x.Algorithm, StringComparer.Ordinal)
            .Select(key => new LicenseSignature(key.Algorithm, key.KeyId,
                Convert.ToBase64String(Sign(key.Algorithm, key.PrivateKey, data))))
            .ToArray();
        EnsureHybrid(signatures.Select(x => x.Algorithm));
        return new(payload, signatures);
    }

    public SignedActivationReceipt SignActivationReceipt(ActivationReceiptPayload payload,
        IEnumerable<HybridPrivateKey> keys)
    {
        var data = CanonicalJson.SerializeActivationReceiptPayload(payload);
        var signatures = keys
            .OrderBy(x => x.Algorithm, StringComparer.Ordinal)
            .Select(key => new LicenseSignature(key.Algorithm, key.KeyId,
                Convert.ToBase64String(Sign(key.Algorithm, key.PrivateKey, data))))
            .ToArray();
        EnsureHybrid(signatures.Select(x => x.Algorithm));
        return new(payload, signatures);
    }

    private static byte[] SignEcdsa(byte[] privateKey, ReadOnlySpan<byte> data)
    {
        using var key = ECDsa.Create();
        key.ImportPkcs8PrivateKey(privateKey, out _);
        return key.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
    }

    private static bool VerifyEcdsa(byte[] publicKey, ReadOnlySpan<byte> data, byte[] signature)
    {
        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(publicKey, out _);
        return key.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
    }

    private static byte[] SignMlDsa(byte[] privateKey, ReadOnlySpan<byte> data)
    {
        var key = MLDsaPrivateKeyParameters.FromEncoding(MLDsaParameters.ml_dsa_65, privateKey);
        var signer = new MLDsaSigner(MLDsaParameters.ml_dsa_65, deterministic: false);
        signer.Init(true, new ParametersWithRandom(key, new SecureRandom()));
        var bytes = data.ToArray();
        signer.BlockUpdate(bytes, 0, bytes.Length);
        return signer.GenerateSignature();
    }

    private static bool VerifyMlDsa(byte[] publicKey, ReadOnlySpan<byte> data, byte[] signature)
    {
        var key = MLDsaPublicKeyParameters.FromEncoding(MLDsaParameters.ml_dsa_65, publicKey);
        var signer = new MLDsaSigner(MLDsaParameters.ml_dsa_65, deterministic: false);
        signer.Init(false, key);
        var bytes = data.ToArray();
        signer.BlockUpdate(bytes, 0, bytes.Length);
        return signer.VerifySignature(signature);
    }

    private static void EnsureHybrid(IEnumerable<string> algorithms)
    {
        var set = algorithms.ToHashSet(StringComparer.Ordinal);
        if (LicenseAlgorithms.RequiredHybridAlgorithms.Any(x => !set.Contains(x)))
            throw new InvalidOperationException("Se requieren firmas ECDSA P-256 y ML-DSA-65.");
    }
}
