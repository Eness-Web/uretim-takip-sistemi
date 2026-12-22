using Mes.Application.Auditing;
using Mes.Application.Authorization;
using Mes.Application.Common;
using Mes.Domain.Auditing;
using Mes.Domain.Authorization;
using Mes.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Mes.Infrastructure.Authorization;

internal sealed class UserAccessService : IUserAccessService
{
    private readonly IDbContextFactory<MesDbContext> _dbFactory;
    private readonly ICurrentUser _currentUser;
    private readonly PermissionGuard _guard;
    private readonly IAuditLogger _audit;

    public UserAccessService(IDbContextFactory<MesDbContext> dbFactory, ICurrentUser currentUser, PermissionGuard guard, IAuditLogger audit)
    {
        _dbFactory = dbFactory;
        _currentUser = currentUser;
        _guard = guard;
        _audit = audit;
    }

    public async Task<AccessScope> GetCurrentAsync()
    {
        var user = await _currentUser.GetAsync();
        return user.UserId is { } id ? await GetAsync(id) : AccessScope.None;
    }

    public async Task<AccessScope> GetAsync(Guid userId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var grants = await db.UserAccessGrants.AsNoTracking().Where(g => g.UserId == userId).ToListAsync();
        return ToScope(grants);
    }

    internal static AccessScope ToScope(IEnumerable<UserAccessGrant> grants)
    {
        var list = grants.ToList();
        if (list.Any(g => g.IsPlantWide))
        {
            return AccessScope.PlantWide;
        }

        return new AccessScope(false,
            list.Where(g => g.LineId is not null).Select(g => g.LineId!.Value).ToHashSet(),
            list.Where(g => g.MachineId is not null).Select(g => g.MachineId!.Value).ToHashSet());
    }

    public async Task<UserAccessModel> GetModelAsync(Guid userId)
    {
        await _guard.RequireAsync(PermissionKeys.UsersView);
        var scope = await GetAsync(userId);
        return new UserAccessModel
        {
            PlantWide = scope.IsPlantWide,
            LineIds = scope.LineIds.Order().ToList(),
            MachineIds = scope.MachineIds.Order().ToList()
        };
    }

    public async Task<OperationResult> SaveAsync(Guid userId, UserAccessModel model)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.UsersManage)) return OperationResult.Fail(PermissionGuard.DeniedMessage);

        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await db.Users.AnyAsync(u => u.Id == userId)) return OperationResult.Fail("Kullanıcı bulunamadı.");

        // Sunucuda doğrula: formdan gelen her hat/makine gerçekten var mı?
        var lineIds = model.PlantWide ? [] : model.LineIds.Distinct().ToList();
        var machines = model.PlantWide ? [] : await db.Machines.AsNoTracking()
            .Where(m => model.MachineIds.Contains(m.Id)).Select(m => new { m.Id, m.LineId }).ToListAsync();
        if (lineIds.Count != await db.Lines.CountAsync(l => lineIds.Contains(l.Id)) ||
            (!model.PlantWide && machines.Count != model.MachineIds.Distinct().Count()))
        {
            return OperationResult.Fail("Geçersiz hat veya makine seçimi.");
        }

        // Hattın tamamı seçildiyse o hattaki tek tek makine seçimleri gereksiz.
        var machineIds = machines.Where(m => !lineIds.Contains(m.LineId)).Select(m => m.Id).ToList();

        var before = ToScope(await db.UserAccessGrants.AsNoTracking().Where(g => g.UserId == userId).ToListAsync());
        db.UserAccessGrants.RemoveRange(db.UserAccessGrants.Where(g => g.UserId == userId));
        if (model.PlantWide)
        {
            db.UserAccessGrants.Add(new UserAccessGrant { UserId = userId });
        }

        db.UserAccessGrants.AddRange(lineIds.Select(id => new UserAccessGrant { UserId = userId, LineId = id }));
        db.UserAccessGrants.AddRange(machineIds.Select(id => new UserAccessGrant { UserId = userId, MachineId = id }));
        await db.SaveChangesAsync();

        await _audit.LogAsync(new AuditEntry(AuditAction.AccessChanged, "User", userId.ToString(), actor.UserId, actor.UserName, new
        {
            Before = Describe(before),
            After = new { model.PlantWide, Lines = lineIds, Machines = machineIds }
        }));
        return OperationResult.Ok();
    }

    private static object Describe(AccessScope s) => new { PlantWide = s.IsPlantWide, Lines = s.LineIds, Machines = s.MachineIds };
}
