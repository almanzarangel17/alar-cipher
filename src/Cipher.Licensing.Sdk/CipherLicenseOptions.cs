namespace Cipher.Licensing.Sdk;

public sealed class CipherLicenseOptions
{
    public required string StorageDirectory { get; init; }
    public Uri? ServerBaseUri { get; init; }
    public bool RequireRevocationPackage { get; init; } = true;
    public bool RequireActivationReceipt { get; init; } = true;
}

public sealed record CipherValidationResult(
    bool IsValid,
    string Code,
    string Message,
    string Mode,
    string? LicenseNumber = null,
    string? LicenseDisplayName = null,
    string? ProductCode = null,
    string? PlanCode = null,
    DateTimeOffset? ExpiresAt = null,
    DateTimeOffset? LastSynchronizedAt = null,
    string? ProtectedApplicationTarget = null);

public sealed record CipherSynchronizationResult(
    bool Succeeded,
    string Message,
    DateTimeOffset? SynchronizedAt,
    CipherValidationResult? OnlineValidation = null);
