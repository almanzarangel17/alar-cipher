using LicensePortal.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace LicenseValidator.Tests;

public sealed class DatabaseLifecycleTests
{
    private const string ConnectionString =
        "Server=.\\SQLEXPRESS;Database=PostQuantumLicensing;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True";

    [Fact]
    public async Task PlanCatalogCanBeListedAndLoadedForEditing()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LicensingDatabase"] = ConnectionString,
            ["SeedDemoAdmin"] = "true"
        }).Build();
        var repository = new LicenseRepository(configuration, new PasswordHasher<string>());
        await repository.EnsureSeedDataAsync();

        var plans = await repository.GetPlansAsync();
        var plan = Assert.Single(plans, x => x.Code == "STANDARD");
        var editable = await repository.GetPlanForEditAsync(plan.PlanId);

        Assert.NotNull(editable);
        Assert.Equal(plan.Name, editable.Name);
        Assert.NotEqual(Guid.Empty, editable.ProductId);
    }

    [Fact]
    public async Task ExpiredLicensesAreAutomaticallyRevoked()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LicensingDatabase"] = ConnectionString,
            ["SeedDemoAdmin"] = "true"
        }).Build();
        var repository = new LicenseRepository(configuration, new PasswordHasher<string>());
        await repository.EnsureSeedDataAsync();

        var userId = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        var licenseId = Guid.NewGuid();
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();
        try
        {
            await using (var insert = new SqlCommand("""
                DECLARE @AdminId UNIQUEIDENTIFIER = (SELECT TOP (1) UserId FROM auth.Users WHERE UserName = 'admin');
                DECLARE @PlanId UNIQUEIDENTIFIER = (SELECT TOP (1) LicensePlanId FROM licensing.LicensePlans WHERE Code = 'STANDARD');
                INSERT INTO auth.Users (UserId, UserName, Email, PasswordHash, GivenName, FamilyName, Status)
                VALUES (@UserId, @UserName, @Email, N'test-hash', N'Test', N'Expiry', 'active');
                INSERT INTO licensing.Customers (CustomerId, CustomerType, LegalName)
                VALUES (@CustomerId, 'individual', N'Test Expiry');
                INSERT INTO licensing.CustomerUsers (CustomerId, UserId) VALUES (@CustomerId, @UserId);
                INSERT INTO licensing.Licenses
                    (LicenseId, LicenseNumber, CustomerId, LicensePlanId, Status, StartsAt, ExpiresAt, CreatedByUserId)
                VALUES (@LicenseId, @Number, @CustomerId, @PlanId, 'active', DATEADD(DAY,-2,SYSUTCDATETIME()),
                        DATEADD(DAY,-1,SYSUTCDATETIME()), @AdminId);
                INSERT INTO licensing.LicenseAssignments (LicenseId, UserId, AssignedByUserId)
                VALUES (@LicenseId, @UserId, @AdminId);
                """, connection))
            {
                insert.Parameters.AddWithValue("@UserId", userId);
                insert.Parameters.AddWithValue("@UserName", $"expiry-{userId:N}");
                insert.Parameters.AddWithValue("@Email", $"expiry-{userId:N}@test.local");
                insert.Parameters.AddWithValue("@CustomerId", customerId);
                insert.Parameters.AddWithValue("@LicenseId", licenseId);
                insert.Parameters.AddWithValue("@Number", $"EXP-{licenseId:N}");
                await insert.ExecuteNonQueryAsync();
            }

            await repository.ProcessExpiredLicensesAsync();
            await using var verify = new SqlCommand("""
                SELECT l.Status,
                       (SELECT COUNT(*) FROM licensing.LicenseRevocations r
                        WHERE r.LicenseId = l.LicenseId AND r.ReasonCode = 'AUTO_EXPIRED' AND r.IsAutomatic = 1)
                FROM licensing.Licenses l WHERE l.LicenseId = @Id;
                """, connection);
            verify.Parameters.AddWithValue("@Id", licenseId);
            await using var reader = await verify.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal("expired", reader.GetString(0));
            Assert.Equal(1, reader.GetInt32(1));
        }
        finally
        {
            await using var cleanup = new SqlCommand("""
                DELETE FROM licensing.LicenseRevocations WHERE LicenseId = @LicenseId;
                DELETE FROM licensing.LicenseAssignments WHERE LicenseId = @LicenseId;
                DELETE FROM licensing.Licenses WHERE LicenseId = @LicenseId;
                DELETE FROM licensing.CustomerUsers WHERE CustomerId = @CustomerId;
                DELETE FROM licensing.Customers WHERE CustomerId = @CustomerId;
                DELETE FROM auth.Users WHERE UserId = @UserId;
                """, connection);
            cleanup.Parameters.AddWithValue("@LicenseId", licenseId);
            cleanup.Parameters.AddWithValue("@CustomerId", customerId);
            cleanup.Parameters.AddWithValue("@UserId", userId);
            await cleanup.ExecuteNonQueryAsync();
        }
    }
}
