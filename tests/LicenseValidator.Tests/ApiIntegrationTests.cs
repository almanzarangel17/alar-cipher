using System.Net;
using System.Net.Http.Json;
using LicensePortal.Models;
using LicenseValidator.Core;
using Microsoft.AspNetCore.Mvc.Testing;

namespace LicenseValidator.Tests;

public sealed class ApiIntegrationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public ApiIntegrationTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.WithWebHostBuilder(_ => { }).CreateClient();
    }

    [Fact]
    public async Task LoginAndTrustBundleEndpointsAreAvailable()
    {
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/Auth/Login")).StatusCode);
        var trust = await _client.GetFromJsonAsync<TrustBundle>("/api/licenses/trust-bundle");
        Assert.NotNull(trust);
        Assert.Contains(trust.Keys, x => x.Algorithm == LicenseAlgorithms.EcdsaP256);
        Assert.Contains(trust.Keys, x => x.Algorithm == LicenseAlgorithms.MlDsa65);
    }

    [Fact]
    public async Task ValidationApiRejectsUnsignedLicense()
    {
        var now = DateTimeOffset.UtcNow;
        var payload = new LicensePayload(1, Guid.NewGuid(), "UNSIGNED", null, Guid.NewGuid(), Guid.NewGuid(),
            "APP", "PLAN", now, now, now.AddDays(1), 1, [], null);
        var response = await _client.PostAsJsonAsync("/api/licenses/validate",
            new ValidateLicenseRequest(new SignedLicenseDocument(payload, [])));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ValidateLicenseResponse>();
        Assert.Equal("MISSING_SIGNATURE", body?.Code);
    }

    [Fact]
    public async Task ActivationApiRejectsUnsignedLicense()
    {
        var now = DateTimeOffset.UtcNow;
        var payload = new LicensePayload(1, Guid.NewGuid(), "UNSIGNED-ACTIVATION", null, Guid.NewGuid(), Guid.NewGuid(),
            "APP", "PLAN", now, now, now.AddDays(1), 1, [], null);
        var response = await _client.PostAsJsonAsync("/api/licenses/activate",
            new ActivateDesktopLicenseRequest(new SignedLicenseDocument(payload, []), "DEVICE-TEST"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }
}
