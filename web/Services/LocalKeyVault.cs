using Microsoft.AspNetCore.DataProtection;

namespace LicensePortal.Services;

public sealed class LocalKeyVault(IWebHostEnvironment environment, IDataProtectionProvider dataProtection)
{
    private readonly IDataProtector _protector = dataProtection.CreateProtector("PostQuantumLicensing.SigningKeys.v1");
    private readonly string _directory = Path.Combine(environment.ContentRootPath, "App_Data", "signing-keys");

    public async Task<string> SaveAsync(string keyIdentifier, byte[] privateKey, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(_directory);
        var fileName = $"{Sanitize(keyIdentifier)}.protected";
        var path = Path.Combine(_directory, fileName);
        await File.WriteAllBytesAsync(path, _protector.Protect(privateKey), cancellationToken);
        return fileName;
    }

    public async Task<byte[]> LoadAsync(string reference, CancellationToken cancellationToken = default)
    {
        var safeName = Path.GetFileName(reference);
        if (!string.Equals(safeName, reference, StringComparison.Ordinal))
            throw new InvalidOperationException("Referencia de clave privada inválida.");
        var path = Path.Combine(_directory, safeName);
        return _protector.Unprotect(await File.ReadAllBytesAsync(path, cancellationToken));
    }

    private static string Sanitize(string value) =>
        string.Concat(value.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_'));
}

