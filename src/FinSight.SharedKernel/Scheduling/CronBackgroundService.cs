using Cronos;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FinSight.SharedKernel.Scheduling;

public abstract class CronBackgroundService : BackgroundService
{
    public const string Disabled = "-";

    private static readonly TimeSpan MaxSingleDelay = TimeSpan.FromDays(1);

    private readonly CronExpression? _expression;
    private readonly TimeProvider _timeProvider;
    private readonly TimeZoneInfo _zone;
    private readonly ILogger _logger;

    protected CronBackgroundService(string cron, TimeProvider timeProvider, ILogger logger, TimeZoneInfo? zone = null)
    {
        ArgumentNullException.ThrowIfNull(cron);
        _timeProvider = timeProvider;
        _logger = logger;
        _zone = zone ?? timeProvider.LocalTimeZone;
        if (cron == Disabled)
        {
            return;
        }
        if (cron.Length == 0)
        {
            throw new ArgumentException("Cron expression must not be empty (use \"-\" to disable the job)", nameof(cron));
        }
        _expression = CronExpression.Parse(cron, CronFormat.IncludeSeconds);
    }

    public bool IsEnabled => _expression is not null;

    protected abstract Task RunScheduledAsync(CancellationToken cancellationToken);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_expression is null)
        {
            _logger.LogInformation("Scheduled job {Job} is disabled (cron \"-\")", GetType().Name);
            return;
        }

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var next = _expression.GetNextOccurrence(_timeProvider.GetUtcNow(), _zone);
                if (next is null)
                {
                    return;
                }

                var remaining = next.Value - _timeProvider.GetUtcNow();
                while (remaining > TimeSpan.Zero)
                {
                    await Task.Delay(remaining < MaxSingleDelay ? remaining : MaxSingleDelay, _timeProvider, stoppingToken);
                    remaining = next.Value - _timeProvider.GetUtcNow();
                }

                try
                {
                    await RunScheduledAsync(stoppingToken);
                }
                catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
                {
                    _logger.LogError(e, "Scheduled job {Job} failed", GetType().Name);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
