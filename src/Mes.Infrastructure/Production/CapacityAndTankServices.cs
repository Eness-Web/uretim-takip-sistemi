using Mes.Application.Auditing;
using Mes.Application.Authorization;
using Mes.Application.Common;
using Mes.Application.Production;
using Mes.Domain.Auditing;
using Mes.Domain.Authorization;
using Mes.Infrastructure.Authorization;
using Mes.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Mes.Infrastructure.Production;

internal sealed class CapacityService : ICapacityService
{
    private readonly IDbContextFactory<MesDbContext> _dbFactory;
    private readonly PermissionGuard _guard;
    private readonly IAuditLogger _audit;
    private readonly IUserAccessService _access;

    public CapacityService(IDbContextFactory<MesDbContext> dbFactory, PermissionGuard guard, IAuditLogger audit, IUserAccessService access)
    {
        _access = access;
        _dbFactory = dbFactory;
        _guard = guard;
        _audit = audit;
    }

    public async Task<IReadOnlyList<CapacityItem>> GetAllAsync()
    {
        await _guard.RequireAsync(PermissionKeys.ProductionView);
        var scope = await _access.GetCurrentAsync();
        await using var db = await _dbFactory.CreateDbContextAsync();
        var items = await db.MachineCapacities.AsNoTracking()
            .Where(c => c.Machine.IsActive && c.Product.IsActive)
            .OrderBy(c => c.Machine.Line.SortOrder).ThenBy(c => c.Machine.SortOrder).ThenBy(c => c.Product.Code)
            .Select(c => new CapacityItem(c.Id, c.MachineId, c.Machine.Name, c.Machine.Type, c.Machine.LineId, c.Machine.Line.Name,
                c.Machine.Line.Color, c.ProductId, c.Product.Name, c.CapacityPerShift, c.Unit,
                c.Product.PiecesPerCase, c.Product.CasesPerPallet))
            .ToListAsync();
        // Erişim alanı dışındaki makinelerin kapasitesi görünmez.
        return items.Where(i => scope.CanSeeMachine(i.MachineId, i.LineId)).ToList();
    }

    public async Task<OperationResult> SaveAsync(CapacityEditModel model)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.CapacitiesManage)) return OperationResult.Fail(PermissionGuard.DeniedMessage);
        if (model.CapacityPerShift is < 1 or > 100_000_000) return OperationResult.Fail("Kapasite 1 ile 100.000.000 arasında olmalı.");
        if (!Enum.IsDefined(model.Unit)) return OperationResult.Fail("Birim geçersiz.");

        await using var db = await _dbFactory.CreateDbContextAsync();
        var capacity = await db.MachineCapacities.Include(c => c.Machine).Include(c => c.Product).FirstOrDefaultAsync(c => c.Id == model.Id);
        if (capacity is null) return OperationResult.Fail("Kapasite kaydı bulunamadı.");

        var before = new { capacity.CapacityPerShift, capacity.Unit };
        capacity.CapacityPerShift = model.CapacityPerShift;
        capacity.Unit = model.Unit;
        await db.SaveChangesAsync();

        await _audit.LogAsync(new AuditEntry(AuditAction.Updated, "MachineCapacity", capacity.Id.ToString(), actor.UserId, actor.UserName,
            new { Machine = capacity.Machine.Name, Product = capacity.Product.Code, Before = before, After = new { model.CapacityPerShift, model.Unit } }));
        return OperationResult.Ok();
    }
}

internal sealed class TankService : ITankService
{
    private readonly IDbContextFactory<MesDbContext> _dbFactory;
    private readonly PermissionGuard _guard;
    private readonly IAuditLogger _audit;
    private readonly IPlantClock _clock;

    public TankService(IDbContextFactory<MesDbContext> dbFactory, PermissionGuard guard, IAuditLogger audit, IPlantClock clock)
    {
        _dbFactory = dbFactory;
        _guard = guard;
        _audit = audit;
        _clock = clock;
    }

    public async Task<IReadOnlyList<TankItem>> GetAllAsync()
    {
        await _guard.RequireAsync(PermissionKeys.TanksView);
        await using var db = await _dbFactory.CreateDbContextAsync();
        var tanks = await db.Tanks.AsNoTracking().OrderBy(t => t.SortOrder).ToListAsync();
        return tanks.Select(t => new TankItem(t.Id, t.Name, t.Gas, t.CapacityKg, t.CurrentKg, t.PressureBar, t.FillRatio,
            _clock.ToLocal(t.UpdatedAtUtc), t.UpdatedByName)).ToList();
    }

    public async Task<OperationResult> UpdateAsync(TankEditModel model)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.TanksManage)) return OperationResult.Fail(PermissionGuard.DeniedMessage);

        await using var db = await _dbFactory.CreateDbContextAsync();
        var tank = await db.Tanks.FirstOrDefaultAsync(t => t.Id == model.Id);
        if (tank is null) return OperationResult.Fail("Tank bulunamadı.");

        var before = new { tank.CapacityKg, tank.CurrentKg, tank.PressureBar };
        try
        {
            tank.Update(model.CapacityKg, model.CurrentKg, model.PressureBar, _clock.UtcNow, actor.DisplayName);
        }
        catch (ArgumentOutOfRangeException ex)
        {
            return OperationResult.Fail(ex.Message.Split(" (Parameter")[0]);
        }

        await db.SaveChangesAsync();
        await _audit.LogAsync(new AuditEntry(AuditAction.Updated, "Tank", tank.Id.ToString(), actor.UserId, actor.UserName,
            new { tank.Name, Before = before, After = new { model.CapacityKg, model.CurrentKg, model.PressureBar } }));
        return OperationResult.Ok();
    }
}
