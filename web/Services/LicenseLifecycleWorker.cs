namespace LicensePortal.Services;

public sealed class LicenseLifecycleWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<LicenseLifecycleWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RunCycleAsync(stoppingToken);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
        while (await timer.WaitForNextTickAsync(stoppingToken))
            await RunCycleAsync(stoppingToken);
    }

    private async Task RunCycleAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<LicenseRepository>();
            var crypto = scope.ServiceProvider.GetRequiredService<LicenseCryptoService>();
            var expired = await repository.ProcessExpiredLicensesAsync(cancellationToken);
            if (expired > 0 || await repository.ShouldGenerateRevocationPackageAsync(cancellationToken))
                await crypto.GenerateRevocationPackageAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error procesando el ciclo automático de licencias.");
        }
    }
}

