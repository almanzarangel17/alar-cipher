USE PostQuantumLicensing;
GO

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;
GO

SET XACT_ABORT ON;
GO

IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'auth') EXEC(N'CREATE SCHEMA auth');
IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'licensing') EXEC(N'CREATE SCHEMA licensing');
IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'audit') EXEC(N'CREATE SCHEMA audit');
GO

/* =========================
   AUTENTICACION Y PERMISOS
   ========================= */

CREATE TABLE auth.Users (
    UserId UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Users PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
    UserName NVARCHAR(80) NOT NULL,
    Email NVARCHAR(320) NOT NULL,
    PasswordHash NVARCHAR(255) NOT NULL,
    GivenName NVARCHAR(100) NOT NULL,
    FamilyName NVARCHAR(100) NOT NULL,
    Status VARCHAR(20) NOT NULL CONSTRAINT DF_Users_Status DEFAULT 'pending',
    EmailVerifiedAt DATETIME2(0) NULL,
    FailedLoginCount SMALLINT NOT NULL CONSTRAINT DF_Users_FailedLoginCount DEFAULT 0,
    LockedUntil DATETIME2(0) NULL,
    LastLoginAt DATETIME2(0) NULL,
    CreatedAt DATETIME2(0) NOT NULL CONSTRAINT DF_Users_CreatedAt DEFAULT SYSUTCDATETIME(),
    UpdatedAt DATETIME2(0) NOT NULL CONSTRAINT DF_Users_UpdatedAt DEFAULT SYSUTCDATETIME(),
    RowVersion ROWVERSION NOT NULL,
    CONSTRAINT CK_Users_Status CHECK (Status IN ('pending', 'active', 'locked', 'disabled')),
    CONSTRAINT CK_Users_FailedLoginCount CHECK (FailedLoginCount >= 0)
);
GO
CREATE UNIQUE INDEX UX_Users_UserName ON auth.Users(UserName);
CREATE UNIQUE INDEX UX_Users_Email ON auth.Users(Email);
GO

CREATE TABLE auth.Roles (
    RoleId SMALLINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Roles PRIMARY KEY,
    Code VARCHAR(50) NOT NULL,
    Name NVARCHAR(100) NOT NULL,
    Description NVARCHAR(300) NULL,
    CONSTRAINT UQ_Roles_Code UNIQUE (Code)
);
GO

CREATE TABLE auth.UserRoles (
    UserId UNIQUEIDENTIFIER NOT NULL,
    RoleId SMALLINT NOT NULL,
    AssignedAt DATETIME2(0) NOT NULL CONSTRAINT DF_UserRoles_AssignedAt DEFAULT SYSUTCDATETIME(),
    AssignedByUserId UNIQUEIDENTIFIER NULL,
    CONSTRAINT PK_UserRoles PRIMARY KEY (UserId, RoleId),
    CONSTRAINT FK_UserRoles_User FOREIGN KEY (UserId) REFERENCES auth.Users(UserId),
    CONSTRAINT FK_UserRoles_Role FOREIGN KEY (RoleId) REFERENCES auth.Roles(RoleId),
    CONSTRAINT FK_UserRoles_AssignedBy FOREIGN KEY (AssignedByUserId) REFERENCES auth.Users(UserId)
);
GO

CREATE TABLE auth.Sessions (
    SessionId UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Sessions PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
    UserId UNIQUEIDENTIFIER NOT NULL,
    RefreshTokenHash BINARY(32) NOT NULL,
    IpAddress VARCHAR(45) NULL,
    UserAgent NVARCHAR(500) NULL,
    CreatedAt DATETIME2(0) NOT NULL CONSTRAINT DF_Sessions_CreatedAt DEFAULT SYSUTCDATETIME(),
    ExpiresAt DATETIME2(0) NOT NULL,
    RevokedAt DATETIME2(0) NULL,
    ReplacedBySessionId UNIQUEIDENTIFIER NULL,
    CONSTRAINT FK_Sessions_User FOREIGN KEY (UserId) REFERENCES auth.Users(UserId),
    CONSTRAINT FK_Sessions_ReplacedBy FOREIGN KEY (ReplacedBySessionId) REFERENCES auth.Sessions(SessionId),
    CONSTRAINT CK_Sessions_Expiry CHECK (ExpiresAt > CreatedAt)
);
GO
CREATE UNIQUE INDEX UX_Sessions_RefreshTokenHash ON auth.Sessions(RefreshTokenHash);
CREATE INDEX IX_Sessions_User_Active ON auth.Sessions(UserId, ExpiresAt) INCLUDE (RevokedAt);
GO

CREATE TABLE auth.PasswordResetTokens (
    PasswordResetTokenId UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_PasswordResetTokens PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
    UserId UNIQUEIDENTIFIER NOT NULL,
    TokenHash BINARY(32) NOT NULL,
    CreatedAt DATETIME2(0) NOT NULL CONSTRAINT DF_PasswordResetTokens_CreatedAt DEFAULT SYSUTCDATETIME(),
    ExpiresAt DATETIME2(0) NOT NULL,
    UsedAt DATETIME2(0) NULL,
    CONSTRAINT FK_PasswordResetTokens_User FOREIGN KEY (UserId) REFERENCES auth.Users(UserId),
    CONSTRAINT UQ_PasswordResetTokens_TokenHash UNIQUE (TokenHash),
    CONSTRAINT CK_PasswordResetTokens_Expiry CHECK (ExpiresAt > CreatedAt)
);
GO

CREATE TABLE auth.LoginAttempts (
    LoginAttemptId BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_LoginAttempts PRIMARY KEY,
    UserId UNIQUEIDENTIFIER NULL,
    AttemptedEmail NVARCHAR(320) NOT NULL,
    WasSuccessful BIT NOT NULL,
    FailureReason VARCHAR(50) NULL,
    IpAddress VARCHAR(45) NULL,
    UserAgent NVARCHAR(500) NULL,
    AttemptedAt DATETIME2(0) NOT NULL CONSTRAINT DF_LoginAttempts_AttemptedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_LoginAttempts_User FOREIGN KEY (UserId) REFERENCES auth.Users(UserId)
);
GO
CREATE INDEX IX_LoginAttempts_Email_Time ON auth.LoginAttempts(AttemptedEmail, AttemptedAt DESC);
GO

/* =========================
   CLIENTES Y CATALOGO
   ========================= */

CREATE TABLE licensing.Customers (
    CustomerId UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Customers PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
    CustomerType VARCHAR(20) NOT NULL,
    LegalName NVARCHAR(200) NOT NULL,
    TaxIdentifier NVARCHAR(50) NULL,
    Status VARCHAR(20) NOT NULL CONSTRAINT DF_Customers_Status DEFAULT 'active',
    CreatedAt DATETIME2(0) NOT NULL CONSTRAINT DF_Customers_CreatedAt DEFAULT SYSUTCDATETIME(),
    UpdatedAt DATETIME2(0) NOT NULL CONSTRAINT DF_Customers_UpdatedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT CK_Customers_Type CHECK (CustomerType IN ('individual', 'organization')),
    CONSTRAINT CK_Customers_Status CHECK (Status IN ('active', 'suspended', 'closed'))
);
GO
CREATE UNIQUE INDEX UX_Customers_TaxIdentifier ON licensing.Customers(TaxIdentifier) WHERE TaxIdentifier IS NOT NULL;
GO

CREATE TABLE licensing.CustomerUsers (
    CustomerId UNIQUEIDENTIFIER NOT NULL,
    UserId UNIQUEIDENTIFIER NOT NULL,
    IsLicenseManager BIT NOT NULL CONSTRAINT DF_CustomerUsers_IsLicenseManager DEFAULT 0,
    AddedAt DATETIME2(0) NOT NULL CONSTRAINT DF_CustomerUsers_AddedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_CustomerUsers PRIMARY KEY (CustomerId, UserId),
    CONSTRAINT FK_CustomerUsers_Customer FOREIGN KEY (CustomerId) REFERENCES licensing.Customers(CustomerId),
    CONSTRAINT FK_CustomerUsers_User FOREIGN KEY (UserId) REFERENCES auth.Users(UserId)
);
GO

CREATE TABLE licensing.Products (
    ProductId UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Products PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
    Code VARCHAR(50) NOT NULL,
    Name NVARCHAR(150) NOT NULL,
    Description NVARCHAR(1000) NULL,
    AccessUrlTemplate NVARCHAR(1000) NULL,
    ErrorUrlTemplate NVARCHAR(1000) NULL,
    IsActive BIT NOT NULL CONSTRAINT DF_Products_IsActive DEFAULT 1,
    CreatedAt DATETIME2(0) NOT NULL CONSTRAINT DF_Products_CreatedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT UQ_Products_Code UNIQUE (Code)
);
GO

CREATE TABLE licensing.LicensePlans (
    LicensePlanId UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_LicensePlans PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
    ProductId UNIQUEIDENTIFIER NOT NULL,
    Code VARCHAR(50) NOT NULL,
    Name NVARCHAR(150) NOT NULL,
    ValidityDays INT NULL,
    MaxUsers INT NOT NULL CONSTRAINT DF_LicensePlans_MaxUsers DEFAULT 1,
    MaxDevicesPerUser INT NOT NULL CONSTRAINT DF_LicensePlans_MaxDevices DEFAULT 1,
    OfflineGraceHours INT NOT NULL CONSTRAINT DF_LicensePlans_OfflineGrace DEFAULT 24,
    IsActive BIT NOT NULL CONSTRAINT DF_LicensePlans_IsActive DEFAULT 1,
    CONSTRAINT FK_LicensePlans_Product FOREIGN KEY (ProductId) REFERENCES licensing.Products(ProductId),
    CONSTRAINT UQ_LicensePlans_Product_Code UNIQUE (ProductId, Code),
    CONSTRAINT CK_LicensePlans_Validity CHECK (ValidityDays IS NULL OR ValidityDays > 0),
    CONSTRAINT CK_LicensePlans_MaxUsers CHECK (MaxUsers > 0),
    CONSTRAINT CK_LicensePlans_MaxDevices CHECK (MaxDevicesPerUser > 0),
    CONSTRAINT CK_LicensePlans_Grace CHECK (OfflineGraceHours >= 0)
);
GO

CREATE TABLE licensing.Features (
    FeatureId UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Features PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
    ProductId UNIQUEIDENTIFIER NOT NULL,
    Code VARCHAR(80) NOT NULL,
    Name NVARCHAR(150) NOT NULL,
    Description NVARCHAR(500) NULL,
    CONSTRAINT FK_Features_Product FOREIGN KEY (ProductId) REFERENCES licensing.Products(ProductId),
    CONSTRAINT UQ_Features_Product_Code UNIQUE (ProductId, Code)
);
GO

CREATE TABLE licensing.PlanFeatures (
    LicensePlanId UNIQUEIDENTIFIER NOT NULL,
    FeatureId UNIQUEIDENTIFIER NOT NULL,
    LimitValue INT NULL,
    CONSTRAINT PK_PlanFeatures PRIMARY KEY (LicensePlanId, FeatureId),
    CONSTRAINT FK_PlanFeatures_Plan FOREIGN KEY (LicensePlanId) REFERENCES licensing.LicensePlans(LicensePlanId),
    CONSTRAINT FK_PlanFeatures_Feature FOREIGN KEY (FeatureId) REFERENCES licensing.Features(FeatureId),
    CONSTRAINT CK_PlanFeatures_Limit CHECK (LimitValue IS NULL OR LimitValue >= 0)
);
GO

/* =========================
   LICENCIAS, FIRMAS Y USO
   ========================= */

CREATE TABLE licensing.SignatureAlgorithms (
    SignatureAlgorithmId SMALLINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_SignatureAlgorithms PRIMARY KEY,
    Code VARCHAR(50) NOT NULL,
    StandardName NVARCHAR(120) NOT NULL,
    SecurityFamily VARCHAR(20) NOT NULL,
    IsActive BIT NOT NULL CONSTRAINT DF_SignatureAlgorithms_IsActive DEFAULT 1,
    CONSTRAINT UQ_SignatureAlgorithms_Code UNIQUE (Code),
    CONSTRAINT CK_SignatureAlgorithms_Family CHECK (SecurityFamily IN ('classical', 'post_quantum'))
);
GO

CREATE TABLE licensing.SigningKeys (
    SigningKeyId UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_SigningKeys PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
    SignatureAlgorithmId SMALLINT NOT NULL,
    KeyIdentifier VARCHAR(100) NOT NULL,
    PublicKey VARBINARY(MAX) NOT NULL,
    PrivateKeyVaultReference NVARCHAR(500) NOT NULL,
    Status VARCHAR(20) NOT NULL CONSTRAINT DF_SigningKeys_Status DEFAULT 'active',
    ValidFrom DATETIME2(0) NOT NULL,
    ValidUntil DATETIME2(0) NULL,
    RevokedAt DATETIME2(0) NULL,
    CreatedAt DATETIME2(0) NOT NULL CONSTRAINT DF_SigningKeys_CreatedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_SigningKeys_Algorithm FOREIGN KEY (SignatureAlgorithmId) REFERENCES licensing.SignatureAlgorithms(SignatureAlgorithmId),
    CONSTRAINT UQ_SigningKeys_KeyIdentifier UNIQUE (KeyIdentifier),
    CONSTRAINT CK_SigningKeys_Status CHECK (Status IN ('active', 'retired', 'revoked')),
    CONSTRAINT CK_SigningKeys_Validity CHECK (ValidUntil IS NULL OR ValidUntil > ValidFrom)
);
GO

CREATE TABLE licensing.Licenses (
    LicenseId UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Licenses PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
    LicenseNumber VARCHAR(80) NOT NULL,
    DisplayName NVARCHAR(150) NULL,
    CustomerId UNIQUEIDENTIFIER NOT NULL,
    LicensePlanId UNIQUEIDENTIFIER NOT NULL,
    Status VARCHAR(20) NOT NULL CONSTRAINT DF_Licenses_Status DEFAULT 'draft',
    IssuedAt DATETIME2(0) NULL,
    StartsAt DATETIME2(0) NOT NULL,
    ExpiresAt DATETIME2(0) NULL,
    PayloadJson NVARCHAR(MAX) NULL,
    PayloadHash BINARY(32) NULL,
    RedirectTemplate NVARCHAR(1000) NULL,
    CreatedByUserId UNIQUEIDENTIFIER NOT NULL,
    CreatedAt DATETIME2(0) NOT NULL CONSTRAINT DF_Licenses_CreatedAt DEFAULT SYSUTCDATETIME(),
    UpdatedAt DATETIME2(0) NOT NULL CONSTRAINT DF_Licenses_UpdatedAt DEFAULT SYSUTCDATETIME(),
    RowVersion ROWVERSION NOT NULL,
    CONSTRAINT FK_Licenses_Customer FOREIGN KEY (CustomerId) REFERENCES licensing.Customers(CustomerId),
    CONSTRAINT FK_Licenses_Plan FOREIGN KEY (LicensePlanId) REFERENCES licensing.LicensePlans(LicensePlanId),
    CONSTRAINT FK_Licenses_CreatedBy FOREIGN KEY (CreatedByUserId) REFERENCES auth.Users(UserId),
    CONSTRAINT UQ_Licenses_LicenseNumber UNIQUE (LicenseNumber),
    CONSTRAINT CK_Licenses_Status CHECK (Status IN ('draft', 'active', 'suspended', 'expired', 'revoked')),
    CONSTRAINT CK_Licenses_Expiry CHECK (ExpiresAt IS NULL OR ExpiresAt > StartsAt),
    CONSTRAINT CK_Licenses_PayloadJson CHECK (PayloadJson IS NULL OR ISJSON(PayloadJson) = 1)
);
GO
CREATE INDEX IX_Licenses_Customer_Status ON licensing.Licenses(CustomerId, Status);
CREATE INDEX IX_Licenses_Expiry ON licensing.Licenses(ExpiresAt) WHERE ExpiresAt IS NOT NULL;
GO

CREATE TABLE licensing.LicenseSignatures (
    LicenseId UNIQUEIDENTIFIER NOT NULL,
    SigningKeyId UNIQUEIDENTIFIER NOT NULL,
    SignatureValue VARBINARY(MAX) NOT NULL,
    SignedAt DATETIME2(0) NOT NULL CONSTRAINT DF_LicenseSignatures_SignedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_LicenseSignatures PRIMARY KEY (LicenseId, SigningKeyId),
    CONSTRAINT FK_LicenseSignatures_License FOREIGN KEY (LicenseId) REFERENCES licensing.Licenses(LicenseId),
    CONSTRAINT FK_LicenseSignatures_Key FOREIGN KEY (SigningKeyId) REFERENCES licensing.SigningKeys(SigningKeyId)
);
GO

CREATE TABLE licensing.LicenseAssignments (
    LicenseAssignmentId UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_LicenseAssignments PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
    LicenseId UNIQUEIDENTIFIER NOT NULL,
    UserId UNIQUEIDENTIFIER NOT NULL,
    AssignedByUserId UNIQUEIDENTIFIER NOT NULL,
    AssignedAt DATETIME2(0) NOT NULL CONSTRAINT DF_LicenseAssignments_AssignedAt DEFAULT SYSUTCDATETIME(),
    UnassignedAt DATETIME2(0) NULL,
    CONSTRAINT FK_LicenseAssignments_License FOREIGN KEY (LicenseId) REFERENCES licensing.Licenses(LicenseId),
    CONSTRAINT FK_LicenseAssignments_User FOREIGN KEY (UserId) REFERENCES auth.Users(UserId),
    CONSTRAINT FK_LicenseAssignments_AssignedBy FOREIGN KEY (AssignedByUserId) REFERENCES auth.Users(UserId),
    CONSTRAINT CK_LicenseAssignments_Dates CHECK (UnassignedAt IS NULL OR UnassignedAt >= AssignedAt)
);
GO
CREATE UNIQUE INDEX UX_LicenseAssignments_Active
    ON licensing.LicenseAssignments(LicenseId, UserId)
    WHERE UnassignedAt IS NULL;
GO

CREATE TABLE licensing.Devices (
    DeviceId UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Devices PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
    UserId UNIQUEIDENTIFIER NOT NULL,
    DeviceFingerprintHash BINARY(32) NOT NULL,
    DisplayName NVARCHAR(150) NULL,
    Platform VARCHAR(50) NULL,
    FirstSeenAt DATETIME2(0) NOT NULL CONSTRAINT DF_Devices_FirstSeenAt DEFAULT SYSUTCDATETIME(),
    LastSeenAt DATETIME2(0) NOT NULL CONSTRAINT DF_Devices_LastSeenAt DEFAULT SYSUTCDATETIME(),
    DisabledAt DATETIME2(0) NULL,
    CONSTRAINT FK_Devices_User FOREIGN KEY (UserId) REFERENCES auth.Users(UserId),
    CONSTRAINT UQ_Devices_User_Fingerprint UNIQUE (UserId, DeviceFingerprintHash)
);
GO

CREATE TABLE licensing.Activations (
    ActivationId UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Activations PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
    LicenseAssignmentId UNIQUEIDENTIFIER NOT NULL,
    DeviceId UNIQUEIDENTIFIER NOT NULL,
    ActivationTokenHash BINARY(32) NOT NULL,
    ActivatedAt DATETIME2(0) NOT NULL CONSTRAINT DF_Activations_ActivatedAt DEFAULT SYSUTCDATETIME(),
    LastValidatedAt DATETIME2(0) NULL,
    DeactivatedAt DATETIME2(0) NULL,
    CONSTRAINT FK_Activations_Assignment FOREIGN KEY (LicenseAssignmentId) REFERENCES licensing.LicenseAssignments(LicenseAssignmentId),
    CONSTRAINT FK_Activations_Device FOREIGN KEY (DeviceId) REFERENCES licensing.Devices(DeviceId),
    CONSTRAINT UQ_Activations_TokenHash UNIQUE (ActivationTokenHash)
);
GO
CREATE UNIQUE INDEX UX_Activations_ActiveDevice
    ON licensing.Activations(LicenseAssignmentId, DeviceId)
    WHERE DeactivatedAt IS NULL;
GO

CREATE TABLE licensing.LicenseRevocations (
    LicenseRevocationId UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_LicenseRevocations PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
    LicenseId UNIQUEIDENTIFIER NOT NULL,
    ReasonCode VARCHAR(50) NOT NULL,
    Notes NVARCHAR(1000) NULL,
    EffectiveAt DATETIME2(0) NOT NULL,
    RevokedByUserId UNIQUEIDENTIFIER NULL,
    IsAutomatic BIT NOT NULL CONSTRAINT DF_LicenseRevocations_IsAutomatic DEFAULT 0,
    CreatedAt DATETIME2(0) NOT NULL CONSTRAINT DF_LicenseRevocations_CreatedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_LicenseRevocations_License FOREIGN KEY (LicenseId) REFERENCES licensing.Licenses(LicenseId),
    CONSTRAINT FK_LicenseRevocations_User FOREIGN KEY (RevokedByUserId) REFERENCES auth.Users(UserId)
);
GO
CREATE INDEX IX_LicenseRevocations_License_Effective ON licensing.LicenseRevocations(LicenseId, EffectiveAt DESC);
GO

CREATE TABLE licensing.RevocationPackages (
    RevocationPackageId UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_RevocationPackages PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
    SequenceNumber BIGINT NOT NULL,
    GeneratedAt DATETIME2(0) NOT NULL CONSTRAINT DF_RevocationPackages_GeneratedAt DEFAULT SYSUTCDATETIME(),
    ValidUntil DATETIME2(0) NOT NULL,
    Payload VARBINARY(MAX) NOT NULL,
    PayloadHash BINARY(32) NOT NULL,
    CONSTRAINT UQ_RevocationPackages_Sequence UNIQUE (SequenceNumber),
    CONSTRAINT UQ_RevocationPackages_Hash UNIQUE (PayloadHash),
    CONSTRAINT CK_RevocationPackages_Validity CHECK (ValidUntil > GeneratedAt)
);
GO

CREATE TABLE licensing.RevocationPackageSignatures (
    RevocationPackageId UNIQUEIDENTIFIER NOT NULL,
    SigningKeyId UNIQUEIDENTIFIER NOT NULL,
    SignatureValue VARBINARY(MAX) NOT NULL,
    CONSTRAINT PK_RevocationPackageSignatures PRIMARY KEY (RevocationPackageId, SigningKeyId),
    CONSTRAINT FK_RevocationPackageSignatures_Package FOREIGN KEY (RevocationPackageId) REFERENCES licensing.RevocationPackages(RevocationPackageId),
    CONSTRAINT FK_RevocationPackageSignatures_Key FOREIGN KEY (SigningKeyId) REFERENCES licensing.SigningKeys(SigningKeyId)
);
GO

CREATE TABLE licensing.ValidationEvents (
    ValidationEventId BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ValidationEvents PRIMARY KEY,
    LicenseId UNIQUEIDENTIFIER NULL,
    UserId UNIQUEIDENTIFIER NULL,
    DeviceId UNIQUEIDENTIFIER NULL,
    ValidationMode VARCHAR(10) NOT NULL,
    ResultCode VARCHAR(50) NOT NULL,
    WasValid BIT NOT NULL,
    IpAddress VARCHAR(45) NULL,
    OccurredAt DATETIME2(0) NOT NULL CONSTRAINT DF_ValidationEvents_OccurredAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_ValidationEvents_License FOREIGN KEY (LicenseId) REFERENCES licensing.Licenses(LicenseId),
    CONSTRAINT FK_ValidationEvents_User FOREIGN KEY (UserId) REFERENCES auth.Users(UserId),
    CONSTRAINT FK_ValidationEvents_Device FOREIGN KEY (DeviceId) REFERENCES licensing.Devices(DeviceId),
    CONSTRAINT CK_ValidationEvents_Mode CHECK (ValidationMode IN ('online', 'offline'))
);
GO
CREATE INDEX IX_ValidationEvents_License_Time ON licensing.ValidationEvents(LicenseId, OccurredAt DESC);
CREATE INDEX IX_ValidationEvents_User_Time ON licensing.ValidationEvents(UserId, OccurredAt DESC);
GO

/* =========================
   AUDITORIA ADMINISTRATIVA
   ========================= */

CREATE TABLE audit.AuditEvents (
    AuditEventId BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_AuditEvents PRIMARY KEY,
    ActorUserId UNIQUEIDENTIFIER NULL,
    ActionCode VARCHAR(80) NOT NULL,
    EntityType VARCHAR(80) NOT NULL,
    EntityId NVARCHAR(100) NULL,
    CorrelationId UNIQUEIDENTIFIER NULL,
    IpAddress VARCHAR(45) NULL,
    DetailsJson NVARCHAR(MAX) NULL,
    OccurredAt DATETIME2(0) NOT NULL CONSTRAINT DF_AuditEvents_OccurredAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_AuditEvents_User FOREIGN KEY (ActorUserId) REFERENCES auth.Users(UserId),
    CONSTRAINT CK_AuditEvents_DetailsJson CHECK (DetailsJson IS NULL OR ISJSON(DetailsJson) = 1)
);
GO
CREATE INDEX IX_AuditEvents_Entity ON audit.AuditEvents(EntityType, EntityId, OccurredAt DESC);
CREATE INDEX IX_AuditEvents_Actor ON audit.AuditEvents(ActorUserId, OccurredAt DESC);
GO
