using LicensePortal.Services;
using LicenseValidator.Core;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration
    .AddJsonFile("connectionstring.json", optional: false, reloadOnChange: true)
    .AddEnvironmentVariables();

builder.Services.AddControllersWithViews();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Auth/Login";
        options.AccessDeniedPath = "/Auth/AccessDenied";
        options.Cookie.Name = "pq_license_session";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
    });
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy("license-api", context =>
        System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 60,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
});
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(builder.Environment.ContentRootPath, "App_Data", "data-protection")));
builder.Services.AddSingleton<IPasswordHasher<string>, PasswordHasher<string>>();
builder.Services.AddSingleton<HybridSignatureProvider>();
builder.Services.AddSingleton<OfflineLicenseValidator>();
builder.Services.AddSingleton<RedirectPolicy>();
builder.Services.AddSingleton<LocalKeyVault>();
builder.Services.AddScoped<LicenseRepository>();
builder.Services.AddScoped<LicenseCryptoService>();
builder.Services.AddHostedService<LicenseLifecycleWorker>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

using (var scope = app.Services.CreateScope())
{
    var repository = scope.ServiceProvider.GetRequiredService<LicenseRepository>();
    await repository.EnsureSchemaUpdatesAsync();
    await repository.EnsureSeedDataAsync();
    var crypto = scope.ServiceProvider.GetRequiredService<LicenseCryptoService>();
    await crypto.EnsureSigningKeysAsync();
    await crypto.SignPendingLicensesAsync();
    if (await repository.ShouldGenerateRevocationPackageAsync())
        await crypto.GenerateRevocationPackageAsync();
}

app.Run();

public partial class Program;
