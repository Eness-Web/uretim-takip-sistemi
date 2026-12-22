using Mes.Application.Auditing;
using Mes.Application.Common;
using Mes.Application.Production;
using Mes.Domain.Auditing;
using Mes.Domain.Authorization;
using Mes.Domain.Production;
using Mes.Infrastructure.Authorization;
using Mes.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Mes.Infrastructure.Production;

internal sealed class PersonnelService : IPersonnelService
{
    private const string EntityType = "Personnel";

    private readonly IDbContextFactory<MesDbContext> _dbFactory;
    private readonly PermissionGuard _guard;
    private readonly IAuditLogger _audit;

    public PersonnelService(IDbContextFactory<MesDbContext> dbFactory, PermissionGuard guard, IAuditLogger audit)
    {
        _dbFactory = dbFactory;
        _guard = guard;
        _audit = audit;
    }

    public async Task<IReadOnlyList<PersonnelItem>> GetAllAsync()
    {
        await _guard.RequireAsync(PermissionKeys.ProductionManage);
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.Personnel.AsNoTracking().OrderByDescending(p => p.IsActive).ThenBy(p => p.FullName)
            .Select(p => new PersonnelItem(p.Id, p.FullName, p.IsActive)).ToListAsync();
    }

    public async Task<OperationResult> SaveAsync(PersonnelEditModel model)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.ProductionManage)) return OperationResult.Fail(PermissionGuard.DeniedMessage);
        var name = model.FullName?.Trim() ?? "";
        if (name.Length == 0) return OperationResult.Fail("Ad soyad gerekli.");
        if (name.Length > 100) return OperationResult.Fail("Ad soyad en fazla 100 karakter olabilir.");

        await using var db = await _dbFactory.CreateDbContextAsync();
        // Aynı ad iki kez olursa operatör ekranında kimin seçildiği anlaşılmaz.
        if (await db.Personnel.AnyAsync(p => p.FullName == name && p.Id != model.Id)) return OperationResult.Fail($"'{name}' zaten listede.");

        Personnel person;
        string? before = null;
        if (model.Id is { } id)
        {
            var existing = await db.Personnel.FirstOrDefaultAsync(p => p.Id == id);
            if (existing is null) return OperationResult.Fail("Personel bulunamadı.");
            person = existing;
            before = person.FullName;
            person.FullName = name;
        }
        else
        {
            person = new Personnel { FullName = name };
            db.Personnel.Add(person);
        }

        await db.SaveChangesAsync();
        await _audit.LogAsync(new AuditEntry(before is null ? AuditAction.Created : AuditAction.Updated, EntityType, person.Id.ToString(),
            actor.UserId, actor.UserName, before is null ? new { person.FullName } : new { Before = before, After = person.FullName }));
        return OperationResult.Ok();
    }

    public async Task<OperationResult> SetActiveAsync(int id, bool isActive)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.ProductionManage)) return OperationResult.Fail(PermissionGuard.DeniedMessage);

        await using var db = await _dbFactory.CreateDbContextAsync();
        var person = await db.Personnel.FirstOrDefaultAsync(p => p.Id == id);
        if (person is null) return OperationResult.Fail("Personel bulunamadı.");
        if (person.IsActive == isActive) return OperationResult.Ok();

        person.IsActive = isActive;
        await db.SaveChangesAsync();
        await _audit.LogAsync(new AuditEntry(isActive ? AuditAction.Reactivated : AuditAction.Deactivated, EntityType, id.ToString(),
            actor.UserId, actor.UserName, new { person.FullName }));
        return OperationResult.Ok();
    }
}
