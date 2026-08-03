using System.Data;
using System.Security.Cryptography;
using System.Text;
using LicensePortal.Models;
using LicenseValidator.Core;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;

namespace LicensePortal.Services;

public sealed class LicenseRepository(
    IConfiguration configuration,
    IPasswordHasher<string> passwordHasher)
{
    private readonly string _connectionString = configuration.GetConnectionString("LicensingDatabase")
        ?? throw new InvalidOperationException("Falta ConnectionStrings:LicensingDatabase.");

    public async Task EnsureSchemaUpdatesAsync()
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            IF COL_LENGTH('licensing.Licenses', 'RedirectTemplate') IS NULL
            BEGIN
                ALTER TABLE licensing.Licenses ADD RedirectTemplate NVARCHAR(1000) NULL;
                EXEC(N'UPDATE l SET RedirectTemplate = p.AccessUrlTemplate
                    FROM licensing.Licenses l
                    JOIN licensing.LicensePlans lp ON lp.LicensePlanId = l.LicensePlanId
                    JOIN licensing.Products p ON p.ProductId = lp.ProductId;');
            END
            IF COL_LENGTH('licensing.Licenses', 'DisplayName') IS NULL
            BEGIN
                ALTER TABLE licensing.Licenses ADD DisplayName NVARCHAR(150) NULL;
            END
            """, connection);
        await command.ExecuteNonQueryAsync();
    }

    public async Task EnsureSeedDataAsync()
    {
        if (!configuration.GetValue("SeedDemoAdmin", true)) return;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();

        var adminId = await ScalarAsync<Guid?>(connection, transaction,
            "SELECT UserId FROM auth.Users WHERE UserName = N'admin';");
        if (adminId is null)
        {
            adminId = Guid.NewGuid();
            var hash = passwordHasher.HashPassword("admin", "0000");
            await ExecuteAsync(connection, transaction, """
                INSERT INTO auth.Users
                    (UserId, UserName, Email, PasswordHash, GivenName, FamilyName, Status, EmailVerifiedAt)
                VALUES
                    (@Id, N'admin', N'admin@local.test', @Hash, N'Administrador', N'Del sistema', 'active', SYSUTCDATETIME());
                """, ("@Id", adminId), ("@Hash", hash));
        }

        await ExecuteAsync(connection, transaction, """
            IF NOT EXISTS (
                SELECT 1 FROM auth.UserRoles ur
                JOIN auth.Roles r ON r.RoleId = ur.RoleId
                WHERE ur.UserId = @Id AND r.Code = 'administrator')
            INSERT INTO auth.UserRoles (UserId, RoleId)
            SELECT @Id, RoleId FROM auth.Roles WHERE Code = 'administrator';
            """, ("@Id", adminId));

        var productId = await ScalarAsync<Guid?>(connection, transaction,
            "SELECT ProductId FROM licensing.Products WHERE Code = 'PQ-SUITE';");
        if (productId is null)
        {
            productId = Guid.NewGuid();
            await ExecuteAsync(connection, transaction, """
                INSERT INTO licensing.Products
                    (ProductId, Code, Name, Description, AccessUrlTemplate, ErrorUrlTemplate)
                VALUES
                    (@Id, 'PQ-SUITE', N'PostQuantum Suite',
                     N'Aplicación protegida por validación híbrida de licencias.',
                     N'/Portal/Index', N'/Auth/AccessDenied');
                """, ("@Id", productId));
        }

        await ExecuteAsync(connection, transaction, """
            IF NOT EXISTS (SELECT 1 FROM licensing.LicensePlans WHERE ProductId = @ProductId AND Code = 'STANDARD')
            INSERT INTO licensing.LicensePlans
                (ProductId, Code, Name, ValidityDays, MaxUsers, MaxDevicesPerUser, OfflineGraceHours)
            VALUES (@ProductId, 'STANDARD', N'Estándar', 365, 1, 3, 72);
            """, ("@ProductId", productId));

        await transaction.CommitAsync();
    }

    public async Task<AuthenticatedUser?> FindUserAsync(string login)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT UserId, UserName, Email, PasswordHash, GivenName, FamilyName, Status
            FROM auth.Users
            WHERE UserName = @Login OR Email = @Login;
            """, connection);
        command.Parameters.AddWithValue("@Login", login.Trim().ToLowerInvariant());
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;
        var id = reader.GetGuid(0);
        var user = new AuthenticatedUser(id, reader.GetString(1), reader.GetString(2), reader.GetString(3),
            reader.GetString(4), reader.GetString(5), reader.GetString(6), []);
        await reader.CloseAsync();

        var roles = new List<string>();
        await using var roleCommand = new SqlCommand("""
            SELECT r.Code FROM auth.UserRoles ur
            JOIN auth.Roles r ON r.RoleId = ur.RoleId
            WHERE ur.UserId = @Id;
            """, connection);
        roleCommand.Parameters.AddWithValue("@Id", id);
        await using var roleReader = await roleCommand.ExecuteReaderAsync();
        while (await roleReader.ReadAsync()) roles.Add(roleReader.GetString(0));
        return user with { Roles = roles };
    }

    public PasswordVerificationResult VerifyPassword(AuthenticatedUser user, string password) =>
        passwordHasher.VerifyHashedPassword(user.UserName, user.PasswordHash, password);

    public async Task RegisterLoginAttemptAsync(AuthenticatedUser? user, string login, bool success,
        string? reason, string? ipAddress, string? userAgent)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            INSERT INTO auth.LoginAttempts
                (UserId, AttemptedEmail, WasSuccessful, FailureReason, IpAddress, UserAgent)
            VALUES (@UserId, @Login, @Success, @Reason, @Ip, @Agent);
            IF @Success = 1 AND @UserId IS NOT NULL
                UPDATE auth.Users SET LastLoginAt = SYSUTCDATETIME(), FailedLoginCount = 0 WHERE UserId = @UserId;
            ELSE IF @UserId IS NOT NULL
                UPDATE auth.Users SET FailedLoginCount = FailedLoginCount + 1 WHERE UserId = @UserId;
            """, connection);
        command.Parameters.Add("@UserId", SqlDbType.UniqueIdentifier).Value = user?.UserId ?? (object)DBNull.Value;
        command.Parameters.AddWithValue("@Login", login.Trim().ToLowerInvariant());
        command.Parameters.AddWithValue("@Success", success);
        command.Parameters.Add("@Reason", SqlDbType.VarChar, 50).Value = reason ?? (object)DBNull.Value;
        command.Parameters.Add("@Ip", SqlDbType.VarChar, 45).Value = ipAddress ?? (object)DBNull.Value;
        command.Parameters.Add("@Agent", SqlDbType.NVarChar, 500).Value = Truncate(userAgent, 500) ?? (object)DBNull.Value;
        await command.ExecuteNonQueryAsync();
    }

    public async Task<IReadOnlyList<UserListItem>> GetUsersAsync()
    {
        var result = new List<UserListItem>();
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT u.UserId, u.UserName, u.Email, CONCAT(u.GivenName, N' ', u.FamilyName), u.Status,
                   STRING_AGG(r.Name, N', '), u.CreatedAt
            FROM auth.Users u
            LEFT JOIN auth.UserRoles ur ON ur.UserId = u.UserId
            LEFT JOIN auth.Roles r ON r.RoleId = ur.RoleId
            GROUP BY u.UserId, u.UserName, u.Email, u.GivenName, u.FamilyName, u.Status, u.CreatedAt
            ORDER BY u.CreatedAt DESC;
            """, connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            result.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                reader.GetString(4), reader.IsDBNull(5) ? "Sin rol" : reader.GetString(5), reader.GetDateTime(6)));
        return result;
    }

    public async Task CreateUserAsync(CreateUserViewModel model, Guid actorId)
    {
        if (model.RoleCode is not ("customer" or "administrator"))
            throw new InvalidOperationException("Rol no disponible para esta demo.");

        var userName = model.UserName.Trim().ToLowerInvariant();
        var email = model.Email.Trim().ToLowerInvariant();
        var hash = passwordHasher.HashPassword(userName, model.Password);
        var userId = Guid.NewGuid();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();

        var exists = await ScalarAsync<int>(connection, transaction,
            "SELECT COUNT(*) FROM auth.Users WHERE UserName = @UserName OR Email = @Email;",
            ("@UserName", userName), ("@Email", email));
        if (exists > 0) throw new InvalidOperationException("El usuario o correo ya existe.");

        await ExecuteAsync(connection, transaction, """
            INSERT INTO auth.Users
                (UserId, UserName, Email, PasswordHash, GivenName, FamilyName, Status, EmailVerifiedAt)
            VALUES (@Id, @UserName, @Email, @Hash, @GivenName, @FamilyName, 'active', SYSUTCDATETIME());
            INSERT INTO auth.UserRoles (UserId, RoleId, AssignedByUserId)
            SELECT @Id, RoleId, @ActorId FROM auth.Roles WHERE Code = @RoleCode;
            """, ("@Id", userId), ("@UserName", userName), ("@Email", email), ("@Hash", hash),
            ("@GivenName", model.GivenName.Trim()), ("@FamilyName", model.FamilyName.Trim()),
            ("@ActorId", actorId), ("@RoleCode", model.RoleCode));

        if (model.RoleCode == "customer")
        {
            var customerId = Guid.NewGuid();
            await ExecuteAsync(connection, transaction, """
                INSERT INTO licensing.Customers (CustomerId, CustomerType, LegalName)
                VALUES (@CustomerId, 'individual', @LegalName);
                INSERT INTO licensing.CustomerUsers (CustomerId, UserId, IsLicenseManager)
                VALUES (@CustomerId, @UserId, 1);
                """, ("@CustomerId", customerId), ("@LegalName", $"{model.GivenName.Trim()} {model.FamilyName.Trim()}"),
                ("@UserId", userId));
        }

        await transaction.CommitAsync();
    }

    public async Task<EditUserProfileViewModel?> GetUserProfileForEditAsync(Guid userId)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT u.UserId, u.UserName, u.Email, u.GivenName, u.FamilyName,
                   COALESCE(STRING_AGG(r.Name, N', '), N'Sin rol')
            FROM auth.Users u
            LEFT JOIN auth.UserRoles ur ON ur.UserId = u.UserId
            LEFT JOIN auth.Roles r ON r.RoleId = ur.RoleId
            WHERE u.UserId = @Id
            GROUP BY u.UserId, u.UserName, u.Email, u.GivenName, u.FamilyName;
            """, connection);
        command.Parameters.AddWithValue("@Id", userId);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;
        return new EditUserProfileViewModel
        {
            UserId = reader.GetGuid(0),
            UserName = reader.GetString(1),
            Email = reader.GetString(2),
            GivenName = reader.GetString(3),
            FamilyName = reader.GetString(4),
            Roles = reader.GetString(5)
        };
    }

    public async Task<bool> UpdateUserProfileAsync(EditUserProfileViewModel model)
    {
        var userName = model.UserName.Trim().ToLowerInvariant();
        var email = model.Email.Trim().ToLowerInvariant();
        var givenName = model.GivenName.Trim();
        var familyName = model.FamilyName.Trim();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();

        var duplicate = await ScalarAsync<int>(connection, transaction, """
            SELECT COUNT(*) FROM auth.Users
            WHERE UserId <> @Id AND (UserName = @UserName OR Email = @Email);
            """, ("@Id", model.UserId), ("@UserName", userName), ("@Email", email));
        if (duplicate > 0) throw new InvalidOperationException("El usuario o correo ya existe.");

        var updated = await ExecuteNonQueryAsync(connection, transaction, """
            UPDATE auth.Users
            SET UserName = @UserName, Email = @Email, GivenName = @GivenName,
                FamilyName = @FamilyName, UpdatedAt = SYSUTCDATETIME()
            WHERE UserId = @Id;
            UPDATE c
            SET LegalName = @LegalName, UpdatedAt = SYSUTCDATETIME()
            FROM licensing.Customers c
            JOIN licensing.CustomerUsers cu ON cu.CustomerId = c.CustomerId
            WHERE cu.UserId = @Id AND c.CustomerType = 'individual';
            """, ("@Id", model.UserId), ("@UserName", userName), ("@Email", email),
            ("@GivenName", givenName), ("@FamilyName", familyName), ("@LegalName", $"{givenName} {familyName}"));
        await transaction.CommitAsync();
        return updated > 0;
    }

    public async Task ToggleUserAsync(Guid userId, Guid actorId)
    {
        if (userId == actorId) throw new InvalidOperationException("No puedes desactivar tu propia cuenta.");
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            UPDATE auth.Users
            SET Status = CASE WHEN Status = 'active' THEN 'disabled' ELSE 'active' END,
                UpdatedAt = SYSUTCDATETIME()
            WHERE UserId = @Id;
            """, connection);
        command.Parameters.AddWithValue("@Id", userId);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<IReadOnlyList<CustomerOption>> GetCustomerOptionsAsync()
    {
        var result = new List<CustomerOption>();
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT DISTINCT u.UserId, CONCAT(u.GivenName, N' ', u.FamilyName, N' · ', u.UserName)
            FROM auth.Users u
            JOIN auth.UserRoles ur ON ur.UserId = u.UserId
            JOIN auth.Roles r ON r.RoleId = ur.RoleId AND r.Code = 'customer'
            WHERE u.Status = 'active'
            ORDER BY 2;
            """, connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) result.Add(new(reader.GetGuid(0), reader.GetString(1)));
        return result;
    }

    public async Task<IReadOnlyList<PlanOption>> GetPlanOptionsAsync()
    {
        var result = new List<PlanOption>();
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT lp.LicensePlanId, CONCAT(p.Name, N' · ', lp.Name)
            FROM licensing.LicensePlans lp
            JOIN licensing.Products p ON p.ProductId = lp.ProductId
            WHERE lp.IsActive = 1 AND p.IsActive = 1 ORDER BY p.Name, lp.Name;
            """, connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) result.Add(new(reader.GetGuid(0), reader.GetString(1)));
        return result;
    }

    public async Task<IReadOnlyList<ProductOption>> GetProductOptionsAsync()
    {
        var result = new List<ProductOption>();
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "SELECT ProductId, Name FROM licensing.Products WHERE IsActive = 1 ORDER BY Name;", connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) result.Add(new(reader.GetGuid(0), reader.GetString(1)));
        return result;
    }

    public async Task<IReadOnlyList<PlanListItem>> GetPlansAsync()
    {
        var result = new List<PlanListItem>();
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT lp.LicensePlanId, p.Name, lp.Code, lp.Name, lp.ValidityDays,
                   lp.MaxUsers, lp.MaxDevicesPerUser, lp.OfflineGraceHours, lp.IsActive
            FROM licensing.LicensePlans lp
            JOIN licensing.Products p ON p.ProductId = lp.ProductId
            ORDER BY p.Name, lp.Name;
            """, connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            result.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetInt32(4), reader.GetInt32(5), reader.GetInt32(6),
                reader.GetInt32(7), reader.GetBoolean(8)));
        return result;
    }

    public async Task<EditPlanViewModel?> GetPlanForEditAsync(Guid planId)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT lp.LicensePlanId, lp.ProductId, p.Name, lp.Code, lp.Name, lp.ValidityDays,
                   lp.MaxUsers, lp.MaxDevicesPerUser, lp.OfflineGraceHours, lp.IsActive
            FROM licensing.LicensePlans lp
            JOIN licensing.Products p ON p.ProductId = lp.ProductId
            WHERE lp.LicensePlanId = @Id;
            """, connection);
        command.Parameters.AddWithValue("@Id", planId);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;
        return new EditPlanViewModel
        {
            PlanId = reader.GetGuid(0), ProductId = reader.GetGuid(1), ProductName = reader.GetString(2),
            Code = reader.GetString(3), Name = reader.GetString(4),
            ValidityDays = reader.IsDBNull(5) ? null : reader.GetInt32(5),
            MaxUsers = reader.GetInt32(6), MaxDevicesPerUser = reader.GetInt32(7),
            OfflineGraceHours = reader.GetInt32(8), IsActive = reader.GetBoolean(9)
        };
    }

    public async Task CreatePlanAsync(EditPlanViewModel model)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            INSERT INTO licensing.LicensePlans
                (ProductId, Code, Name, ValidityDays, MaxUsers, MaxDevicesPerUser, OfflineGraceHours, IsActive)
            VALUES (@ProductId, @Code, @Name, @ValidityDays, @MaxUsers, @MaxDevices, @Grace, @IsActive);
            """, connection);
        command.Parameters.AddWithValue("@ProductId", model.ProductId);
        command.Parameters.AddWithValue("@Code", model.Code.Trim().ToUpperInvariant());
        command.Parameters.AddWithValue("@Name", model.Name.Trim());
        command.Parameters.AddWithValue("@ValidityDays", model.ValidityDays ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("@MaxUsers", model.MaxUsers);
        command.Parameters.AddWithValue("@MaxDevices", model.MaxDevicesPerUser);
        command.Parameters.AddWithValue("@Grace", model.OfflineGraceHours);
        command.Parameters.AddWithValue("@IsActive", model.IsActive);
        try { await command.ExecuteNonQueryAsync(); }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        { throw new InvalidOperationException("Ya existe un plan con ese código para el producto."); }
    }

    public async Task<bool> UpdatePlanAsync(EditPlanViewModel model)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            UPDATE licensing.LicensePlans
            SET Name = @Name, ValidityDays = @ValidityDays, MaxUsers = @MaxUsers,
                MaxDevicesPerUser = @MaxDevices, OfflineGraceHours = @Grace, IsActive = @IsActive
            WHERE LicensePlanId = @Id;
            """, connection);
        command.Parameters.AddWithValue("@Id", model.PlanId);
        command.Parameters.AddWithValue("@Name", model.Name.Trim());
        command.Parameters.AddWithValue("@ValidityDays", model.ValidityDays ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("@MaxUsers", model.MaxUsers);
        command.Parameters.AddWithValue("@MaxDevices", model.MaxDevicesPerUser);
        command.Parameters.AddWithValue("@Grace", model.OfflineGraceHours);
        command.Parameters.AddWithValue("@IsActive", model.IsActive);
        return await command.ExecuteNonQueryAsync() == 1;
    }

    public async Task<LicensePayload> CreateLicenseAsync(CreateLicenseViewModel model, Guid actorId)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();

        var customerId = await ScalarAsync<Guid?>(connection, transaction,
            "SELECT TOP (1) CustomerId FROM licensing.CustomerUsers WHERE UserId = @UserId;",
            ("@UserId", model.UserId));
        if (customerId is null) throw new InvalidOperationException("El usuario seleccionado no pertenece a un cliente.");

        var plan = await GetPlanDetailsAsync(connection, transaction, model.PlanId);
        if (plan is null) throw new InvalidOperationException("El plan seleccionado no está activo.");

        var licenseId = Guid.NewGuid();
        var number = $"PQ-{DateTime.UtcNow:yyyyMMdd}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(5))}";
        var now = DateTimeOffset.UtcNow;
        var expiresAt = model.ValidityMonths is not null
            ? now.AddMonths(model.ValidityMonths.Value)
            : plan.Value.ValidityDays is not null ? now.AddDays(plan.Value.ValidityDays.Value) : (DateTimeOffset?)null;
        var displayName = string.IsNullOrWhiteSpace(model.DisplayName) ? null : model.DisplayName.Trim();
        var payload = new LicensePayload(1, licenseId, number, displayName, customerId.Value, model.UserId,
            plan.Value.ProductCode, plan.Value.PlanCode, now, now, expiresAt,
            plan.Value.MaxDevices, [], string.IsNullOrWhiteSpace(model.RedirectTemplate) ? null : model.RedirectTemplate.Trim());
        var payloadBytes = CanonicalJson.SerializeLicensePayload(payload);
        var payloadJson = Encoding.UTF8.GetString(payloadBytes);
        await ExecuteAsync(connection, transaction, """
            INSERT INTO licensing.Licenses
                (LicenseId, LicenseNumber, DisplayName, CustomerId, LicensePlanId, Status, IssuedAt, StartsAt,
                 ExpiresAt, PayloadJson, PayloadHash, RedirectTemplate, CreatedByUserId)
            VALUES
                (@LicenseId, @Number, @DisplayName, @CustomerId, @PlanId, 'draft', NULL, @StartsAt,
                 @ExpiresAt, @PayloadJson, @PayloadHash, @RedirectTemplate, @ActorId);
            INSERT INTO licensing.LicenseAssignments (LicenseId, UserId, AssignedByUserId)
            VALUES (@LicenseId, @UserId, @ActorId);
            """, ("@LicenseId", licenseId), ("@Number", number), ("@DisplayName", displayName),
            ("@CustomerId", customerId),
            ("@PlanId", model.PlanId), ("@StartsAt", now.UtcDateTime),
            ("@ExpiresAt", payload.ExpiresAt?.UtcDateTime),
            ("@PayloadJson", payloadJson), ("@PayloadHash", SHA256.HashData(payloadBytes)),
            ("@RedirectTemplate", payload.RedirectTemplate),
            ("@ActorId", actorId), ("@UserId", model.UserId));
        await transaction.CommitAsync();
        return payload;
    }

    public async Task<IReadOnlyList<AdminLicenseItem>> GetAdminLicensesAsync()
    {
        var result = new List<AdminLicenseItem>();
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT l.LicenseId, l.LicenseNumber, l.DisplayName, c.LegalName, p.Name, lp.Name, l.Status,
                   l.StartsAt, l.ExpiresAt, CONCAT(u.GivenName, N' ', u.FamilyName), l.RedirectTemplate
            FROM licensing.Licenses l
            JOIN licensing.Customers c ON c.CustomerId = l.CustomerId
            JOIN licensing.LicensePlans lp ON lp.LicensePlanId = l.LicensePlanId
            JOIN licensing.Products p ON p.ProductId = lp.ProductId
            LEFT JOIN licensing.LicenseAssignments la ON la.LicenseId = l.LicenseId AND la.UnassignedAt IS NULL
            LEFT JOIN auth.Users u ON u.UserId = la.UserId
            ORDER BY l.CreatedAt DESC;
            """, connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            result.Add(new(reader.GetGuid(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.GetString(3), reader.GetString(4), reader.GetString(5), reader.GetString(6),
                reader.GetDateTime(7), reader.IsDBNull(8) ? null : reader.GetDateTime(8),
                reader.IsDBNull(9) ? "Sin asignar" : reader.GetString(9),
                reader.IsDBNull(10) ? null : reader.GetString(10)));
        return result;
    }

    public async Task<EditLicenseRedirectViewModel?> GetLicenseRedirectForEditAsync(Guid licenseId)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT LicenseId, LicenseNumber, RedirectTemplate
            FROM licensing.Licenses WHERE LicenseId = @Id;
            """, connection);
        command.Parameters.AddWithValue("@Id", licenseId);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;
        return new EditLicenseRedirectViewModel
        {
            LicenseId = reader.GetGuid(0),
            LicenseNumber = reader.GetString(1),
            RedirectTemplate = reader.IsDBNull(2) ? null : reader.GetString(2)
        };
    }

    public async Task<LicensePayload?> UpdateLicenseRedirectAsync(Guid licenseId, string? redirectTemplate, Guid actorId)
    {
        _ = actorId;
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using (var command = new SqlCommand("""
            UPDATE licensing.Licenses
            SET RedirectTemplate = @RedirectTemplate, UpdatedAt = SYSUTCDATETIME()
            WHERE LicenseId = @Id AND Status <> 'revoked';
            """, connection))
        {
            command.Parameters.AddWithValue("@Id", licenseId);
            command.Parameters.AddWithValue("@RedirectTemplate",
                string.IsNullOrWhiteSpace(redirectTemplate) ? DBNull.Value : redirectTemplate.Trim());
            if (await command.ExecuteNonQueryAsync() == 0) return null;
        }
        return await BuildLicensePayloadAsync(connection, licenseId, CancellationToken.None);
    }

    public async Task RevokeLicenseAsync(Guid licenseId, Guid actorId)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await ExecuteAsync(connection, transaction, """
            UPDATE licensing.Licenses SET Status = 'revoked', UpdatedAt = SYSUTCDATETIME()
            WHERE LicenseId = @LicenseId AND Status <> 'revoked';
            IF @@ROWCOUNT > 0
                INSERT INTO licensing.LicenseRevocations
                    (LicenseId, ReasonCode, Notes, EffectiveAt, RevokedByUserId)
                VALUES (@LicenseId, 'ADMIN_REVOKED', N'Revocada desde el panel administrativo.', SYSUTCDATETIME(), @ActorId);
            """, ("@LicenseId", licenseId), ("@ActorId", actorId));
        await transaction.CommitAsync();
    }

    public async Task<IReadOnlyList<MyLicenseItem>> GetMyLicensesAsync(Guid userId)
    {
        var licenses = new List<MyLicenseItem>();
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT l.LicenseId, la.LicenseAssignmentId, l.LicenseNumber, l.DisplayName, p.Name, lp.Name, l.Status,
                   l.StartsAt, l.ExpiresAt,
                   COALESCE(TRY_CONVERT(INT, JSON_VALUE(l.PayloadJson, '$.maxDevices')), lp.MaxDevicesPerUser),
                   p.AccessUrlTemplate
            FROM licensing.LicenseAssignments la
            JOIN licensing.Licenses l ON l.LicenseId = la.LicenseId
            JOIN licensing.LicensePlans lp ON lp.LicensePlanId = l.LicensePlanId
            JOIN licensing.Products p ON p.ProductId = lp.ProductId
            WHERE la.UserId = @UserId AND la.UnassignedAt IS NULL
            ORDER BY l.CreatedAt DESC;
            """, connection);
        command.Parameters.AddWithValue("@UserId", userId);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            licenses.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3), reader.GetString(4),
                reader.GetString(5), reader.GetString(6), reader.GetDateTime(7),
                reader.IsDBNull(8) ? null : reader.GetDateTime(8), reader.GetInt32(9),
                reader.IsDBNull(10) ? null : reader.GetString(10), []));
        await reader.CloseAsync();

        for (var i = 0; i < licenses.Count; i++)
        {
            var activations = new List<ActivationItem>();
            await using var activationCommand = new SqlCommand("""
                SELECT a.ActivationId, COALESCE(d.DisplayName, N'Dispositivo'), d.Platform,
                       a.ActivatedAt, a.LastValidatedAt
                FROM licensing.Activations a
                JOIN licensing.Devices d ON d.DeviceId = a.DeviceId
                WHERE a.LicenseAssignmentId = @AssignmentId AND a.DeactivatedAt IS NULL
                ORDER BY a.ActivatedAt DESC;
                """, connection);
            activationCommand.Parameters.AddWithValue("@AssignmentId", licenses[i].AssignmentId);
            await using var activationReader = await activationCommand.ExecuteReaderAsync();
            while (await activationReader.ReadAsync())
                activations.Add(new(activationReader.GetGuid(0), activationReader.GetString(1),
                    activationReader.IsDBNull(2) ? null : activationReader.GetString(2), activationReader.GetDateTime(3),
                    activationReader.IsDBNull(4) ? null : activationReader.GetDateTime(4)));
            licenses[i] = licenses[i] with { Activations = activations };
        }
        return licenses;
    }

    public async Task<Guid?> GetAssignedLicenseIdByNumberAsync(string licenseNumber, Guid userId)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT TOP (1) l.LicenseId
            FROM licensing.Licenses l
            JOIN licensing.LicenseAssignments la
              ON la.LicenseId = l.LicenseId AND la.UnassignedAt IS NULL
            WHERE l.LicenseNumber = @Number AND la.UserId = @UserId;
            """, connection);
        command.Parameters.AddWithValue("@Number", licenseNumber);
        command.Parameters.AddWithValue("@UserId", userId);
        return await command.ExecuteScalarAsync() is Guid id ? id : null;
    }

    public async Task ActivateLicenseAsync(Guid assignmentId, Guid userId, string? userAgent)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        var maxDevices = await ScalarAsync<int?>(connection, transaction, """
            SELECT COALESCE(TRY_CONVERT(INT, JSON_VALUE(l.PayloadJson, '$.maxDevices')), lp.MaxDevicesPerUser)
            FROM licensing.LicenseAssignments la
            JOIN licensing.Licenses l ON l.LicenseId = la.LicenseId
            JOIN licensing.LicensePlans lp ON lp.LicensePlanId = l.LicensePlanId
            WHERE la.LicenseAssignmentId = @AssignmentId AND la.UserId = @UserId
              AND la.UnassignedAt IS NULL AND l.Status = 'active'
              AND (l.ExpiresAt IS NULL OR l.ExpiresAt > SYSUTCDATETIME());
            """, ("@AssignmentId", assignmentId), ("@UserId", userId));
        if (maxDevices is null) throw new InvalidOperationException("La licencia no está disponible para activación.");

        var activeCount = await ScalarAsync<int>(connection, transaction,
            "SELECT COUNT(*) FROM licensing.Activations WHERE LicenseAssignmentId = @Id AND DeactivatedAt IS NULL;",
            ("@Id", assignmentId));
        if (activeCount >= maxDevices) throw new InvalidOperationException("Alcanzaste el límite de dispositivos del plan.");

        var fingerprint = SHA256.HashData(Encoding.UTF8.GetBytes($"{userId}:{userAgent}"));
        var deviceId = await ScalarAsync<Guid?>(connection, transaction,
            "SELECT DeviceId FROM licensing.Devices WHERE UserId = @UserId AND DeviceFingerprintHash = @Hash;",
            ("@UserId", userId), ("@Hash", fingerprint));
        if (deviceId is null)
        {
            deviceId = Guid.NewGuid();
            await ExecuteAsync(connection, transaction, """
                INSERT INTO licensing.Devices (DeviceId, UserId, DeviceFingerprintHash, DisplayName, Platform)
                VALUES (@Id, @UserId, @Hash, N'Navegador actual', @Platform);
                """, ("@Id", deviceId), ("@UserId", userId), ("@Hash", fingerprint),
                ("@Platform", DetectPlatform(userAgent)));
        }

        var alreadyActive = await ScalarAsync<int>(connection, transaction, """
            SELECT COUNT(*) FROM licensing.Activations
            WHERE LicenseAssignmentId = @AssignmentId AND DeviceId = @DeviceId AND DeactivatedAt IS NULL;
            """, ("@AssignmentId", assignmentId), ("@DeviceId", deviceId));
        if (alreadyActive > 0) throw new InvalidOperationException("Este dispositivo ya está activado.");

        await ExecuteAsync(connection, transaction, """
            INSERT INTO licensing.Activations (LicenseAssignmentId, DeviceId, ActivationTokenHash, LastValidatedAt)
            VALUES (@AssignmentId, @DeviceId, @TokenHash, SYSUTCDATETIME());
            """, ("@AssignmentId", assignmentId), ("@DeviceId", deviceId),
            ("@TokenHash", SHA256.HashData(RandomNumberGenerator.GetBytes(64))));
        await transaction.CommitAsync();
    }

    public async Task ActivateDesktopDeviceAsync(LicensePayload license, string deviceFingerprint,
        string? deviceName, string? platform, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(deviceFingerprint) || deviceFingerprint.Length > 256)
            throw new InvalidOperationException("La huella del dispositivo no es válida.");
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable,
            cancellationToken);
        var assignmentId = await ScalarAsync<Guid?>(connection, transaction, """
            SELECT la.LicenseAssignmentId
            FROM licensing.LicenseAssignments la
            JOIN licensing.Licenses l ON l.LicenseId = la.LicenseId
            WHERE l.LicenseId = @LicenseId AND la.UserId = @UserId AND la.UnassignedAt IS NULL
              AND l.Status = 'active' AND (l.ExpiresAt IS NULL OR l.ExpiresAt > SYSUTCDATETIME());
            """, ("@LicenseId", license.LicenseId), ("@UserId", license.AssignedUserId));
        if (assignmentId is null) throw new InvalidOperationException("La licencia no está disponible para activación.");

        var fingerprintHash = SHA256.HashData(Encoding.UTF8.GetBytes(deviceFingerprint));
        var deviceId = await ScalarAsync<Guid?>(connection, transaction, """
            SELECT DeviceId FROM licensing.Devices
            WHERE UserId = @UserId AND DeviceFingerprintHash = @Hash AND DisabledAt IS NULL;
            """, ("@UserId", license.AssignedUserId), ("@Hash", fingerprintHash));
        if (deviceId is not null)
        {
            var alreadyActive = await ScalarAsync<int>(connection, transaction, """
                SELECT COUNT(*) FROM licensing.Activations
                WHERE LicenseAssignmentId = @AssignmentId AND DeviceId = @DeviceId AND DeactivatedAt IS NULL;
                """, ("@AssignmentId", assignmentId), ("@DeviceId", deviceId));
            if (alreadyActive > 0)
            {
                await ExecuteAsync(connection, transaction, """
                    UPDATE licensing.Devices SET LastSeenAt = SYSUTCDATETIME() WHERE DeviceId = @DeviceId;
                    UPDATE licensing.Activations SET LastValidatedAt = SYSUTCDATETIME()
                    WHERE LicenseAssignmentId = @AssignmentId AND DeviceId = @DeviceId AND DeactivatedAt IS NULL;
                    """, ("@DeviceId", deviceId), ("@AssignmentId", assignmentId));
                await transaction.CommitAsync(cancellationToken);
                return;
            }
        }

        var activeCount = await ScalarAsync<int>(connection, transaction,
            "SELECT COUNT(*) FROM licensing.Activations WHERE LicenseAssignmentId = @Id AND DeactivatedAt IS NULL;",
            ("@Id", assignmentId));
        if (activeCount >= license.MaxDevices)
            throw new InvalidOperationException("Se alcanzó el límite de dispositivos de la licencia.");

        if (deviceId is null)
        {
            deviceId = Guid.NewGuid();
            await ExecuteAsync(connection, transaction, """
                INSERT INTO licensing.Devices
                    (DeviceId, UserId, DeviceFingerprintHash, DisplayName, Platform)
                VALUES (@Id, @UserId, @Hash, @Name, @Platform);
                """, ("@Id", deviceId), ("@UserId", license.AssignedUserId), ("@Hash", fingerprintHash),
                ("@Name", Truncate(deviceName, 150) ?? "Cipher Desktop"),
                ("@Platform", Truncate(platform, 50) ?? "desktop"));
        }
        await ExecuteAsync(connection, transaction, """
            INSERT INTO licensing.Activations (LicenseAssignmentId, DeviceId, ActivationTokenHash, LastValidatedAt)
            VALUES (@AssignmentId, @DeviceId, @TokenHash, SYSUTCDATETIME());
            """, ("@AssignmentId", assignmentId), ("@DeviceId", deviceId),
            ("@TokenHash", SHA256.HashData(RandomNumberGenerator.GetBytes(64))));
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task DeactivateAsync(Guid activationId, Guid userId)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            UPDATE a SET DeactivatedAt = SYSUTCDATETIME()
            FROM licensing.Activations a
            JOIN licensing.LicenseAssignments la ON la.LicenseAssignmentId = a.LicenseAssignmentId
            WHERE a.ActivationId = @ActivationId AND la.UserId = @UserId AND a.DeactivatedAt IS NULL;
            """, connection);
        command.Parameters.AddWithValue("@ActivationId", activationId);
        command.Parameters.AddWithValue("@UserId", userId);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<DashboardViewModel> GetDashboardAsync()
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT
                (SELECT COUNT(*) FROM licensing.Licenses WHERE Status = 'active'),
                (SELECT COUNT(*) FROM auth.Users WHERE Status = 'active'),
                (SELECT COUNT(*) FROM licensing.Customers WHERE Status = 'active'),
                (SELECT COUNT(*) FROM licensing.Licenses WHERE Status = 'revoked');
            """, connection);
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        return new(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2), reader.GetInt32(3));
    }

    public async Task<IReadOnlyList<StoredSigningKey>> GetActiveSigningKeysAsync(
        CancellationToken cancellationToken = default)
    {
        var result = new List<StoredSigningKey>();
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand("""
            SELECT sk.SigningKeyId, sa.Code, sk.KeyIdentifier, sk.PublicKey, sk.PrivateKeyVaultReference
            FROM licensing.SigningKeys sk
            JOIN licensing.SignatureAlgorithms sa ON sa.SignatureAlgorithmId = sk.SignatureAlgorithmId
            WHERE sk.Status = 'active' AND sk.ValidFrom <= SYSUTCDATETIME()
              AND (sk.ValidUntil IS NULL OR sk.ValidUntil > SYSUTCDATETIME())
            ORDER BY sa.Code, sk.CreatedAt DESC;
            """, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            result.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2),
                (byte[])reader[3], reader.GetString(4)));
        return result;
    }

    public async Task InsertSigningKeyAsync(string algorithm, string keyIdentifier, byte[] publicKey,
        string vaultReference, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand("""
            INSERT INTO licensing.SigningKeys
                (SignatureAlgorithmId, KeyIdentifier, PublicKey, PrivateKeyVaultReference, ValidFrom)
            SELECT SignatureAlgorithmId, @KeyIdentifier, @PublicKey, @VaultReference, SYSUTCDATETIME()
            FROM licensing.SignatureAlgorithms WHERE Code = @Algorithm AND IsActive = 1;
            """, connection);
        command.Parameters.AddWithValue("@Algorithm", algorithm);
        command.Parameters.AddWithValue("@KeyIdentifier", keyIdentifier);
        command.Parameters.Add("@PublicKey", SqlDbType.VarBinary, -1).Value = publicKey;
        command.Parameters.AddWithValue("@VaultReference", vaultReference);
        if (await command.ExecuteNonQueryAsync(cancellationToken) != 1)
            throw new InvalidOperationException($"No existe el algoritmo activo {algorithm}.");
    }

    public async Task PersistLicenseSignaturesAsync(SignedLicenseDocument document,
        CancellationToken cancellationToken = default)
    {
        var payloadBytes = CanonicalJson.SerializeLicensePayload(document.Payload);
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        await ExecuteAsync(connection, transaction, """
            DELETE FROM licensing.LicenseSignatures WHERE LicenseId = @LicenseId;
            UPDATE licensing.Licenses
            SET PayloadJson = @PayloadJson, PayloadHash = @PayloadHash, Status = 'active',
                IssuedAt = COALESCE(IssuedAt, SYSUTCDATETIME()), UpdatedAt = SYSUTCDATETIME()
            WHERE LicenseId = @LicenseId;
            """, ("@LicenseId", document.Payload.LicenseId),
            ("@PayloadJson", Encoding.UTF8.GetString(payloadBytes)),
            ("@PayloadHash", SHA256.HashData(payloadBytes)));
        foreach (var signature in document.Signatures)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO licensing.LicenseSignatures (LicenseId, SigningKeyId, SignatureValue)
                SELECT @LicenseId, SigningKeyId, @Signature
                FROM licensing.SigningKeys WHERE KeyIdentifier = @KeyIdentifier AND Status = 'active';
                """, ("@LicenseId", document.Payload.LicenseId), ("@KeyIdentifier", signature.KeyId),
                ("@Signature", Convert.FromBase64String(signature.ValueBase64)));
        }
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<LicensePayload>> GetUnsignedLicensePayloadsAsync(
        CancellationToken cancellationToken = default)
    {
        var ids = new List<Guid>();
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using (var command = new SqlCommand("""
            SELECT l.LicenseId FROM licensing.Licenses l
            WHERE l.Status IN ('draft', 'active')
              AND NOT EXISTS (SELECT 1 FROM licensing.LicenseSignatures s WHERE s.LicenseId = l.LicenseId);
            """, connection))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            while (await reader.ReadAsync(cancellationToken)) ids.Add(reader.GetGuid(0));

        var result = new List<LicensePayload>();
        foreach (var id in ids)
        {
            var payload = await BuildLicensePayloadAsync(connection, id, cancellationToken);
            if (payload is not null) result.Add(payload);
        }
        return result;
    }

    public async Task<SignedLicenseDocument?> GetSignedLicenseDocumentAsync(Guid licenseId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        string? json;
        await using (var payloadCommand = new SqlCommand(
            "SELECT PayloadJson FROM licensing.Licenses WHERE LicenseId = @Id;", connection))
        {
            payloadCommand.Parameters.AddWithValue("@Id", licenseId);
            json = await payloadCommand.ExecuteScalarAsync(cancellationToken) as string;
        }
        if (string.IsNullOrWhiteSpace(json)) return null;
        LicensePayload payload;
        try { payload = CanonicalJson.DeserializeLicensePayload(json); }
        catch (Exception) when (json.Contains("\"version\"", StringComparison.OrdinalIgnoreCase))
        {
            payload = await BuildLicensePayloadAsync(connection, licenseId, cancellationToken)
                ?? throw new InvalidOperationException("No se pudo reconstruir la licencia.");
        }

        var signatureRows = new List<LicenseSignature>();
        await using var command = new SqlCommand("""
            SELECT sa.Code, sk.KeyIdentifier, ls.SignatureValue
            FROM licensing.LicenseSignatures ls
            JOIN licensing.SigningKeys sk ON sk.SigningKeyId = ls.SigningKeyId
            JOIN licensing.SignatureAlgorithms sa ON sa.SignatureAlgorithmId = sk.SignatureAlgorithmId
            WHERE ls.LicenseId = @Id ORDER BY sa.Code;
            """, connection);
        command.Parameters.AddWithValue("@Id", licenseId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            signatureRows.Add(new(reader.GetString(0), reader.GetString(1), Convert.ToBase64String((byte[])reader[2])));
        return new(payload, signatureRows);
    }

    public async Task<LicenseDatabaseState?> GetLicenseDatabaseStateAsync(Guid licenseId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand("""
            SELECT l.LicenseId, l.LicenseNumber, l.Status, l.ExpiresAt, la.UserId, l.RedirectTemplate
            FROM licensing.Licenses l
            JOIN licensing.LicensePlans lp ON lp.LicensePlanId = l.LicensePlanId
            JOIN licensing.Products p ON p.ProductId = lp.ProductId
            JOIN licensing.LicenseAssignments la ON la.LicenseId = l.LicenseId AND la.UnassignedAt IS NULL
            WHERE l.LicenseId = @Id;
            """, connection);
        command.Parameters.AddWithValue("@Id", licenseId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) return null;
        return new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2),
            reader.IsDBNull(3) ? null : reader.GetDateTime(3), reader.GetGuid(4),
            reader.IsDBNull(5) ? null : reader.GetString(5));
    }

    public async Task RecordValidationAsync(Guid licenseId, Guid userId, bool valid, string resultCode,
        string? ipAddress, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand("""
            INSERT INTO licensing.ValidationEvents
                (LicenseId, UserId, ValidationMode, ResultCode, WasValid, IpAddress)
            VALUES
                (CASE WHEN EXISTS (SELECT 1 FROM licensing.Licenses WHERE LicenseId = @LicenseId) THEN @LicenseId END,
                 CASE WHEN EXISTS (SELECT 1 FROM auth.Users WHERE UserId = @UserId) THEN @UserId END,
                 'online', @ResultCode, @Valid, @IpAddress);
            """, connection);
        command.Parameters.AddWithValue("@LicenseId", licenseId);
        command.Parameters.AddWithValue("@UserId", userId);
        command.Parameters.AddWithValue("@ResultCode", resultCode);
        command.Parameters.AddWithValue("@Valid", valid);
        command.Parameters.Add("@IpAddress", SqlDbType.VarChar, 45).Value = ipAddress ?? (object)DBNull.Value;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<int> ProcessExpiredLicensesAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand("""
            DECLARE @Expired TABLE (LicenseId UNIQUEIDENTIFIER);
            UPDATE licensing.Licenses
            SET Status = 'expired', UpdatedAt = SYSUTCDATETIME()
            OUTPUT inserted.LicenseId INTO @Expired(LicenseId)
            WHERE Status = 'active' AND ExpiresAt IS NOT NULL AND ExpiresAt <= SYSUTCDATETIME();

            INSERT INTO licensing.LicenseRevocations
                (LicenseId, ReasonCode, Notes, EffectiveAt, IsAutomatic)
            SELECT e.LicenseId, 'AUTO_EXPIRED', N'Vencimiento automático de la licencia.', SYSUTCDATETIME(), 1
            FROM @Expired e
            WHERE NOT EXISTS (SELECT 1 FROM licensing.LicenseRevocations r
                              WHERE r.LicenseId = e.LicenseId AND r.ReasonCode = 'AUTO_EXPIRED');
            SELECT COUNT(*) FROM @Expired;
            """, connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken));
    }

    public async Task<bool> ShouldGenerateRevocationPackageAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand("""
            SELECT CASE WHEN NOT EXISTS (SELECT 1 FROM licensing.RevocationPackages)
                      OR EXISTS (SELECT 1 FROM licensing.RevocationPackages
                                 HAVING MAX(GeneratedAt) < DATEADD(HOUR, -1, SYSUTCDATETIME()))
                        THEN 1 ELSE 0 END;
            """, connection);
        return Convert.ToBoolean(await command.ExecuteScalarAsync(cancellationToken));
    }

    public async Task<long> GetNextRevocationSequenceAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(
            "SELECT ISNULL(MAX(SequenceNumber), 0) + 1 FROM licensing.RevocationPackages WITH (UPDLOCK, HOLDLOCK);", connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken));
    }

    public async Task<IReadOnlyList<string>> GetRevokedLicenseNumbersAsync(
        CancellationToken cancellationToken = default)
    {
        var result = new List<string>();
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand("""
            SELECT LicenseNumber FROM licensing.Licenses
            WHERE Status IN ('revoked', 'expired') ORDER BY LicenseNumber;
            """, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken)) result.Add(reader.GetString(0));
        return result;
    }

    public async Task PersistRevocationPackageAsync(SignedRevocationPackage package,
        CancellationToken cancellationToken = default)
    {
        var payloadBytes = CanonicalJson.SerializeRevocationPayload(package.Payload);
        var packageId = Guid.NewGuid();
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        await ExecuteAsync(connection, transaction, """
            INSERT INTO licensing.RevocationPackages
                (RevocationPackageId, SequenceNumber, GeneratedAt, ValidUntil, Payload, PayloadHash)
            VALUES (@Id, @Sequence, @GeneratedAt, @ValidUntil, @Payload, @Hash);
            """, ("@Id", packageId), ("@Sequence", package.Payload.SequenceNumber),
            ("@GeneratedAt", package.Payload.GeneratedAt.UtcDateTime), ("@ValidUntil", package.Payload.ValidUntil.UtcDateTime),
            ("@Payload", payloadBytes), ("@Hash", SHA256.HashData(payloadBytes)));
        foreach (var signature in package.Signatures)
            await ExecuteAsync(connection, transaction, """
                INSERT INTO licensing.RevocationPackageSignatures
                    (RevocationPackageId, SigningKeyId, SignatureValue)
                SELECT @PackageId, SigningKeyId, @Signature FROM licensing.SigningKeys
                WHERE KeyIdentifier = @KeyIdentifier AND Status = 'active';
                """, ("@PackageId", packageId), ("@KeyIdentifier", signature.KeyId),
                ("@Signature", Convert.FromBase64String(signature.ValueBase64)));
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<SignedRevocationPackage?> GetLatestRevocationPackageAsync(
        CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        Guid packageId;
        byte[] payloadBytes;
        await using (var command = new SqlCommand("""
            SELECT TOP (1) RevocationPackageId, Payload FROM licensing.RevocationPackages
            ORDER BY SequenceNumber DESC;
            """, connection))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            if (!await reader.ReadAsync(cancellationToken)) return null;
            packageId = reader.GetGuid(0);
            payloadBytes = (byte[])reader[1];
        }
        var payload = CanonicalJson.DeserializeRevocationPayload(Encoding.UTF8.GetString(payloadBytes));
        var signatures = new List<LicenseSignature>();
        await using var signatureCommand = new SqlCommand("""
            SELECT sa.Code, sk.KeyIdentifier, s.SignatureValue
            FROM licensing.RevocationPackageSignatures s
            JOIN licensing.SigningKeys sk ON sk.SigningKeyId = s.SigningKeyId
            JOIN licensing.SignatureAlgorithms sa ON sa.SignatureAlgorithmId = sk.SignatureAlgorithmId
            WHERE s.RevocationPackageId = @Id ORDER BY sa.Code;
            """, connection);
        signatureCommand.Parameters.AddWithValue("@Id", packageId);
        await using var signatureReader = await signatureCommand.ExecuteReaderAsync(cancellationToken);
        while (await signatureReader.ReadAsync(cancellationToken))
            signatures.Add(new(signatureReader.GetString(0), signatureReader.GetString(1),
                Convert.ToBase64String((byte[])signatureReader[2])));
        return new(payload, signatures);
    }

    private static async Task<LicensePayload?> BuildLicensePayloadAsync(SqlConnection connection, Guid licenseId,
        CancellationToken cancellationToken)
    {
        Guid customerId;
        Guid userId;
        string number;
        string? displayName;
        string productCode;
        string planCode;
        DateTime issued;
        DateTime starts;
        DateTime? expires;
        int maxDevices;
        string? redirect;
        await using (var command = new SqlCommand("""
            SELECT l.LicenseNumber, l.DisplayName, l.CustomerId, la.UserId, p.Code, lp.Code,
                   COALESCE(l.IssuedAt, l.CreatedAt), l.StartsAt, l.ExpiresAt,
                   COALESCE(TRY_CONVERT(INT, JSON_VALUE(l.PayloadJson, '$.maxDevices')), lp.MaxDevicesPerUser),
                   l.RedirectTemplate
            FROM licensing.Licenses l
            JOIN licensing.LicensePlans lp ON lp.LicensePlanId = l.LicensePlanId
            JOIN licensing.Products p ON p.ProductId = lp.ProductId
            JOIN licensing.LicenseAssignments la ON la.LicenseId = l.LicenseId AND la.UnassignedAt IS NULL
            WHERE l.LicenseId = @Id;
            """, connection))
        {
            command.Parameters.AddWithValue("@Id", licenseId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken)) return null;
            number = reader.GetString(0);
            displayName = reader.IsDBNull(1) ? null : reader.GetString(1);
            customerId = reader.GetGuid(2);
            userId = reader.GetGuid(3);
            productCode = reader.GetString(4);
            planCode = reader.GetString(5);
            issued = reader.GetDateTime(6);
            starts = reader.GetDateTime(7);
            expires = reader.IsDBNull(8) ? null : reader.GetDateTime(8);
            maxDevices = reader.GetInt32(9);
            redirect = reader.IsDBNull(10) ? null : reader.GetString(10);
        }
        var features = new List<LicenseFeature>();
        await using (var command = new SqlCommand("""
            SELECT f.Code, pf.LimitValue
            FROM licensing.Licenses l
            JOIN licensing.PlanFeatures pf ON pf.LicensePlanId = l.LicensePlanId
            JOIN licensing.Features f ON f.FeatureId = pf.FeatureId
            WHERE l.LicenseId = @Id ORDER BY f.Code;
            """, connection))
        {
            command.Parameters.AddWithValue("@Id", licenseId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                features.Add(new(reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetInt32(1)));
        }
        return new(1, licenseId, number, displayName, customerId, userId, productCode, planCode,
            ToUtcOffset(issued), ToUtcOffset(starts), expires is null ? null : ToUtcOffset(expires.Value),
            maxDevices, features, redirect);
    }

    private static async Task<(string ProductCode, string PlanCode, int MaxDevices, int? ValidityDays, string? RedirectTemplate)?>
        GetPlanDetailsAsync(SqlConnection connection, SqlTransaction transaction, Guid planId)
    {
        await using var command = new SqlCommand("""
            SELECT p.Code, lp.Code, lp.MaxDevicesPerUser, lp.ValidityDays, p.AccessUrlTemplate
            FROM licensing.LicensePlans lp
            JOIN licensing.Products p ON p.ProductId = lp.ProductId
            WHERE lp.LicensePlanId = @Id AND lp.IsActive = 1 AND p.IsActive = 1;
            """, connection, transaction);
        command.Parameters.AddWithValue("@Id", planId);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;
        return (reader.GetString(0), reader.GetString(1), reader.GetInt32(2),
            reader.IsDBNull(3) ? null : reader.GetInt32(3),
            reader.IsDBNull(4) ? null : reader.GetString(4));
    }

    private static DateTimeOffset ToUtcOffset(DateTime value) =>
        new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private static async Task ExecuteAsync(SqlConnection connection, SqlTransaction transaction, string sql,
        params (string Name, object? Value)[] parameters)
    {
        await using var command = new SqlCommand(sql, connection, transaction);
        AddParameters(command, parameters);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<int> ExecuteNonQueryAsync(SqlConnection connection, SqlTransaction transaction, string sql,
        params (string Name, object? Value)[] parameters)
    {
        await using var command = new SqlCommand(sql, connection, transaction);
        AddParameters(command, parameters);
        return await command.ExecuteNonQueryAsync();
    }

    private static async Task<T?> ScalarAsync<T>(SqlConnection connection, SqlTransaction transaction, string sql,
        params (string Name, object? Value)[] parameters)
    {
        await using var command = new SqlCommand(sql, connection, transaction);
        AddParameters(command, parameters);
        var result = await command.ExecuteScalarAsync();
        if (result is null or DBNull) return default;
        return (T)result;
    }

    private static void AddParameters(SqlCommand command, IEnumerable<(string Name, object? Value)> parameters)
    {
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
    }

    private static string? Truncate(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value[..Math.Min(value.Length, max)];

    private static string DetectPlatform(string? userAgent)
    {
        if (userAgent?.Contains("Windows", StringComparison.OrdinalIgnoreCase) == true) return "Windows";
        if (userAgent?.Contains("Android", StringComparison.OrdinalIgnoreCase) == true) return "Android";
        if (userAgent?.Contains("iPhone", StringComparison.OrdinalIgnoreCase) == true) return "iOS";
        if (userAgent?.Contains("Mac", StringComparison.OrdinalIgnoreCase) == true) return "macOS";
        return "Web";
    }
}
