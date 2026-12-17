namespace WinGate.Web.Services;

public class IpBlacklistCleanupService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<IpBlacklistCleanupService> _logger;

    public IpBlacklistCleanupService(IServiceScopeFactory scopeFactory, ILogger<IpBlacklistCleanupService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
                using var scope = _scopeFactory.CreateScope();
                var service = scope.ServiceProvider.GetRequiredService<IpSecurityService>();
                await service.CleanupExpiredAsync();
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "IP 黑名单清理失败");
            }
        }
    }
}
