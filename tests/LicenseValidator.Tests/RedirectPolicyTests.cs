using LicensePortal.Services;
using LicenseValidator.Core;

namespace LicenseValidator.Tests;

public sealed class RedirectPolicyTests
{
    private static LicensePayload Payload() => new(1, Guid.NewGuid(), "PQ-123", "Licencia demo", Guid.NewGuid(), Guid.NewGuid(),
        "APP", "PLAN", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1), 1, [], null);

    [Fact]
    public void AllowsLocalParameterizedPath()
    {
        var policy = new RedirectPolicy();
        Assert.Equal("/app/PQ-123", policy.Resolve("/app/{licenseNumber}", Payload()));
    }

    [Fact]
    public void AllowsAnyHttpOrHttpsPageAndRejectsDangerousSchemes()
    {
        var policy = new RedirectPolicy();
        Assert.Equal("http://127.0.0.1:5128/", policy.Resolve("http://127.0.0.1:5128", Payload()));
        Assert.Equal("https://cualquier-pagina.example/access", policy.Resolve("https://cualquier-pagina.example/access", Payload()));
        Assert.Null(policy.Resolve("javascript:alert(1)", Payload()));
        Assert.Null(policy.Resolve("file:///C:/secreto.txt", Payload()));
    }

    [Fact]
    public void AllowsDesktopProtocolsAndStoresLocalPathsForDesktopOnly()
    {
        var policy = new RedirectPolicy();
        Assert.True(policy.IsSafeTemplate("cipher://launch?license={licenseNumber}"));
        Assert.Equal("cipher://launch/?license=PQ-123", policy.Resolve("cipher://launch?license={licenseNumber}", Payload()));
        Assert.True(policy.IsSafeTemplate(@"C:\Apps\Editor"));
        Assert.Null(policy.Resolve(@"C:\Apps\Editor", Payload()));
    }
}
