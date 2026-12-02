using Microsoft.Extensions.Options;

namespace TerminkoBackend.Infrastructure.Jobs;

/// <summary>
/// Runs <see cref="SessionGenerator"/> once at startup and then every
/// <see cref="SessionGeneratorOptions.Interval"/>.
/// </summary>
public class SessionGeneratorJob(
    IServiceScopeFactory scopeFactory,
    IOptions<SessionGeneratorOptions> options,
    ILogger<SessionGeneratorJob> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using PeriodicTimer timer = new(options.Value.Interval);

        try
        {
            do
            {
                await RunOnceAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Application is shutting down.
        }
    }

    private async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            // The job is a singleton, but DbContext is scoped: create a scope per run.
            await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
            SessionGenerator generator = scope.ServiceProvider.GetRequiredService<SessionGenerator>();

            int created = await generator.GenerateAsync(cancellationToken: stoppingToken);
            if (created > 0)
                logger.LogInformation("Session generator created {Count} session(s)", created);
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            // Never let one failed run (e.g. database briefly down) stop the job.
            logger.LogError(ex, "Session generation failed");
        }
    }
}
