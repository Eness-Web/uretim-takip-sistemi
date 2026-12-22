using Mes.Application.Authorization;
using Mes.Application.Production;
using Mes.Domain.Authorization;
using Mes.Domain.Production;
using Mes.Infrastructure.Authorization;
using Mes.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Mes.Infrastructure.Production;

internal sealed class ProductionReportService : IProductionReportService
{
    private readonly IDbContextFactory<MesDbContext> _dbFactory;
    private readonly PermissionGuard _guard;
    private readonly ProductionReportBuilder _builder;
    private readonly IUserAccessService _access;

    public ProductionReportService(IDbContextFactory<MesDbContext> dbFactory, PermissionGuard guard, ProductionReportBuilder builder,
        IUserAccessService access)
    {
        _access = access;
        _dbFactory = dbFactory;
        _guard = guard;
        _builder = builder;
    }

    public async Task<ProductionReport> BuildAsync(ReportPeriod period, string? machineName = null, IReadOnlyCollection<int>? lineIds = null)
    {
        await _guard.RequireAsync(PermissionKeys.ReportsView);
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await _builder.BuildAsync(db, period, machineName, lineIds, await _access.GetCurrentAsync());
    }
}

/// <summary>
/// Raporu yetki sormadan üretir. Ekran (yetkili kullanıcı) ve zamanlayıcı (kullanıcı yok) aynı kodu kullanır;
/// yetki kontrolü çağıran tarafta yapılır.
/// </summary>
internal sealed class ProductionReportBuilder
{
    private readonly ProductionStats _stats;

    public ProductionReportBuilder(ProductionStats stats) => _stats = stats;

    /// <param name="scope">Ekrandan çağrılınca kullanıcının erişim alanı; zamanlayıcıda null (tüm fabrika).</param>
    public async Task<ProductionReport> BuildAsync(MesDbContext db, ReportPeriod period, string? machineName, IReadOnlyCollection<int>? lineIds,
        AccessScope? scope = null)
    {
        var data = await _stats.LoadAsync(db, period.Start, period.End, lineIds, machineName, scope);

        var periodDays = Enumerable.Range(0, period.End.DayNumber - period.Start.DayNumber + 1).Select(period.Start.AddDays).ToList();

        var lines = data.Lines.Select(line =>
        {
            var days = data.Days.Where(d => d.LineId == line.Id).ToList();
            var products = data.OutputRecords.Where(r => r.LineId == line.Id)
                .GroupBy(r => new { r.Product.Code, r.Product.Name })
                .Select(g => new ProductTotal(g.Key.Code, g.Key.Name, g.Sum(r => r.GoodQuantity), g.Sum(r => r.ScrapQuantity)))
                .OrderByDescending(p => p.Good)
                .ToList();

            // Makine verimi: dönemdeki günlük verimlerin ortalaması. Hat verimi: makine verimlerinin ortalaması.
            var machineRows = line.Machines.Select(m =>
            {
                var machineDays = periodDays.Select(d => _stats.Machine(data, m, d)).ToList();
                var effs = machineDays.Where(d => d.Efficiency is not null).Select(d => d.Efficiency!.Value).ToList();
                var top = data.Downtimes.Where(d => d.MachineId == m.Id && d.ProductionDate >= period.Start && d.ProductionDate <= period.End)
                    .GroupBy(d => d.Reason.Name)
                    .Select(g => new { Reason = g.Key, Minutes = g.Sum(d => d.DurationMinutes(data.NowUtc)) })
                    .OrderByDescending(g => g.Minutes)
                    .FirstOrDefault();
                return new MachineReportRow(m.Id, m.Name, m.Type, effs.Count == 0 ? null : effs.Average(),
                    machineDays.Sum(d => d.Net), machineDays.Select(d => d.Unit).FirstOrDefault(u => u is not null),
                    machineDays.Sum(d => d.DowntimeCount), machineDays.Sum(d => d.DowntimeMinutes),
                    top?.Reason, top?.Minutes ?? 0);
            }).ToList();
            var lineEff = machineRows.Where(r => r.Efficiency is not null).Select(r => r.Efficiency!.Value).ToList();

            return new LineReport(line.Id, line.Name, line.Color, ProductionStats.Kpi(days),
                lineEff.Count == 0 ? null : lineEff.Average(),
                days.OrderBy(d => d.Date).Select(d => ProductionStats.Point(d.Date, [d])).ToList(),
                products,
                machineRows.Where(r => machineName == null || r.Name == machineName).ToList(),
                ProductionStats.Reasons(data.Downtimes.Where(d => d.Machine.LineId == line.Id), data.NowUtc));
        }).ToList();

        var allMachines = data.Lines.SelectMany(l => l.Machines).ToList();
        var machines = allMachines.Where(m => machineName == null || m.Name == machineName).ToList();
        var nameCounts = allMachines.GroupBy(m => m.Name).OrderBy(g => g.Min(m => m.SortOrder)).ThenBy(g => g.Key)
            .Select(g => new MachineNameCount(g.Key, g.Count())).ToList();

        return new ProductionReport(
            period,
            machineName,
            ProductionStats.Kpi(data.Days),
            lines,
            ProductionStats.Reasons(data.Downtimes, data.NowUtc),
            data.Downtimes.Count,
            data.Downtimes.Select(d => d.MachineId).Distinct().Count(),
            machines.Count,
            nameCounts);
    }
}
