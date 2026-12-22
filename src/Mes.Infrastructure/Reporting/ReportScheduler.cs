using Mes.Application.Common;
using Mes.Application.Reporting;
using Mes.Domain.Production;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Mes.Infrastructure.Reporting;

/// <summary>
/// Arka planda çalışır: Pazartesi saat 07:00'dan sonra geçen haftanın, ayın 1'inde 07:00'dan sonra
/// geçen ayın raporunu gönderir. ReportDispatch.AutoKey sayesinde uygulama yeniden başlasa da tekrar göndermez.
/// </summary>
internal sealed class ReportScheduler : BackgroundService
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(15);

    private readonly IServiceScopeFactory _scopes;
    private readonly IPlantClock _clock;
    private readonly ReportOptions _options;
    private readonly ILogger<ReportScheduler> _logger;

    public ReportScheduler(IServiceScopeFactory scopes, IPlantClock clock, IOptions<ReportOptions> options, ILogger<ReportScheduler> logger)
    {
        _scopes = scopes;
        _clock = clock;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.SchedulerEnabled)
        {
            _logger.LogInformation("Rapor zamanlayıcısı kapalı (Reporting:SchedulerEnabled=false).");
            return;
        }

        using var timer = new PeriodicTimer(CheckInterval);
        do
        {
            try
            {
                await RunDueAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Bir hata zamanlayıcıyı öldürmesin; bir sonraki turda tekrar dener.
                _logger.LogError(ex, "Zamanlanmış rapor gönderilemedi.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RunDueAsync(CancellationToken ct)
    {
        foreach (var period in DuePeriods(_clock.LocalNow, _options.SendHour))
        {
            using var scope = _scopes.CreateScope();
            var mailer = scope.ServiceProvider.GetRequiredService<IReportMailer>();
            if (await mailer.SendScheduledAsync(period, ct))
            {
                _logger.LogInformation("Zamanlanmış rapor gönderildi: {Type} {Start}", period.Type, period.Start);
            }
        }
    }

    /// <summary>Şu an gönderilmiş olması gereken dönemler (saf fonksiyon: test edilebilir).</summary>
    internal static IEnumerable<ReportPeriod> DuePeriods(DateTime localNow, int sendHour)
    {
        var today = DateOnly.FromDateTime(localNow);
        var pastHour = localNow.Hour >= sendHour;

        // Haftanın herhangi bir günü: geçen hafta henüz gönderilmediyse gönder (Pazartesi saatten önceyse bekle).
        if (today.DayOfWeek != DayOfWeek.Monday || pastHour)
        {
            yield return ReportPeriod.WeekOf(today).Previous();
        }

        if (today.Day != 1 || pastHour)
        {
            yield return ReportPeriod.MonthOf(today).Previous();
        }
    }
}
