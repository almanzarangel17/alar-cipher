using System.ComponentModel.DataAnnotations;
using LicenseValidator.Core;

namespace LicensePortal.Models;

public sealed class LoginViewModel
{
    [Required(ErrorMessage = "Escribe tu usuario o correo.")]
    [Display(Name = "Usuario o correo")]
    public string Login { get; set; } = string.Empty;

    [Required(ErrorMessage = "Escribe tu contrasena.")]
    [DataType(DataType.Password)]
    [Display(Name = "Contrasena")]
    public string Password { get; set; } = string.Empty;

    public bool RememberMe { get; set; }
}

public sealed record AuthenticatedUser(Guid UserId, string UserName, string Email, string PasswordHash,
    string GivenName, string FamilyName, string Status, IReadOnlyList<string> Roles);

public sealed record UserListItem(Guid UserId, string UserName, string Email, string FullName,
    string Status, string Roles, DateTime CreatedAt);

public sealed class CreateUserViewModel
{
    [Required, StringLength(80, MinimumLength = 3)]
    [Display(Name = "Nombre de usuario")]
    public string UserName { get; set; } = string.Empty;

    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required, StringLength(100)]
    [Display(Name = "Nombre")]
    public string GivenName { get; set; } = string.Empty;

    [Required, StringLength(100)]
    [Display(Name = "Apellido")]
    public string FamilyName { get; set; } = string.Empty;

    [Required, StringLength(100, MinimumLength = 4)]
    [DataType(DataType.Password)]
    [Display(Name = "Contrasena inicial")]
    public string Password { get; set; } = string.Empty;

    [Required]
    [Display(Name = "Rol")]
    public string RoleCode { get; set; } = "customer";
}

public sealed class EditUserProfileViewModel
{
    public Guid UserId { get; set; }

    [Required, StringLength(80, MinimumLength = 3)]
    [Display(Name = "Nombre de usuario")]
    public string UserName { get; set; } = string.Empty;

    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required, StringLength(100)]
    [Display(Name = "Nombre")]
    public string GivenName { get; set; } = string.Empty;

    [Required, StringLength(100)]
    [Display(Name = "Apellido")]
    public string FamilyName { get; set; } = string.Empty;

    public string Roles { get; set; } = string.Empty;
}

public sealed record CustomerOption(Guid UserId, string DisplayName);
public sealed record PlanOption(Guid PlanId, string DisplayName);
public sealed record ProductOption(Guid ProductId, string DisplayName);

public sealed record PlanListItem(Guid PlanId, string ProductName, string Code, string Name,
    int? ValidityDays, int MaxUsers, int MaxDevicesPerUser, int OfflineGraceHours, bool IsActive);

public sealed class EditPlanViewModel
{
    public Guid PlanId { get; set; }
    [Required]
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;

    [Required, StringLength(50), RegularExpression("^[A-Za-z0-9_-]+$", ErrorMessage = "Usa letras, numeros, guion o guion bajo.")]
    [Display(Name = "Codigo")]
    public string Code { get; set; } = string.Empty;

    [Required, StringLength(150)]
    [Display(Name = "Nombre")]
    public string Name { get; set; } = string.Empty;

    [Range(1, 3650)]
    [Display(Name = "Vigencia predeterminada (dias)")]
    public int? ValidityDays { get; set; }

    [Range(1, 1000)]
    [Display(Name = "Usuarios maximos")]
    public int MaxUsers { get; set; } = 1;

    [Range(1, 100)]
    [Display(Name = "Dispositivos por usuario")]
    public int MaxDevicesPerUser { get; set; } = 1;

    [Range(0, 8760)]
    [Display(Name = "Tolerancia sin conexion (horas)")]
    public int OfflineGraceHours { get; set; } = 24;

    [Display(Name = "Plan activo")]
    public bool IsActive { get; set; } = true;

    public IReadOnlyList<ProductOption> Products { get; set; } = [];
}

public sealed class CreateLicenseViewModel
{
    [StringLength(150)]
    [Display(Name = "Apodo de la licencia")]
    public string? DisplayName { get; set; }

    [Required]
    [Display(Name = "Cliente")]
    public Guid UserId { get; set; }

    [Required]
    [Display(Name = "Plan")]
    public Guid PlanId { get; set; }

    [Range(1, 60)]
    [Display(Name = "Vigencia (meses)")]
    public int? ValidityMonths { get; set; }

    [StringLength(1000)]
    [Display(Name = "Destino despues de validar")]
    public string? RedirectTemplate { get; set; }

    public IReadOnlyList<CustomerOption> Customers { get; set; } = [];
    public IReadOnlyList<PlanOption> Plans { get; set; } = [];
}

public sealed class EditLicenseRedirectViewModel
{
    public Guid LicenseId { get; set; }
    public string LicenseNumber { get; set; } = string.Empty;

    [StringLength(1000)]
    [Display(Name = "Destino despues de validar")]
    public string? RedirectTemplate { get; set; }
}

public sealed record AdminLicenseItem(Guid LicenseId, string LicenseNumber, string? DisplayName, string CustomerName,
    string ProductName, string PlanName, string Status, DateTime StartsAt, DateTime? ExpiresAt,
    string AssignedUser, string? RedirectTemplate);

public sealed record ActivationItem(Guid ActivationId, string DeviceName, string? Platform,
    DateTime ActivatedAt, DateTime? LastValidatedAt);

public sealed record MyLicenseItem(Guid LicenseId, Guid AssignmentId, string LicenseNumber, string? DisplayName,
    string ProductName, string PlanName, string Status, DateTime StartsAt, DateTime? ExpiresAt,
    int MaxDevices, string? AccessUrl, IReadOnlyList<ActivationItem> Activations);

public sealed record DashboardViewModel(int ActiveLicenses, int Users, int Customers, int RevokedLicenses);

public sealed record StoredSigningKey(Guid SigningKeyId, string Algorithm, string KeyIdentifier,
    byte[] PublicKey, string PrivateKeyVaultReference);

public sealed record LicenseDatabaseState(Guid LicenseId, string LicenseNumber, string Status,
    DateTime? ExpiresAt, Guid AssignedUserId, string? RedirectTemplate);

public sealed record ValidateLicenseRequest(SignedLicenseDocument License, string? DeviceFingerprint = null);

public sealed record ValidateLicenseResponse(bool Valid, string Code, string Message,
    string? RedirectUrl = null, DateTimeOffset? ValidatedAt = null);

public sealed record ActivateDesktopLicenseRequest(SignedLicenseDocument License, string DeviceFingerprint,
    string? DeviceName = null, string? Platform = null);
