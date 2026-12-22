using Mes.Domain.Auditing;
using Mes.Domain.Authorization;
using Mes.Domain.Production;
using Mes.Domain.Security;
using Mes.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Mes.Infrastructure.Persistence;

/// <summary>
/// Uygulamanın veritabanı oturumu. IdentityDbContext'ten miras aldığı için
/// Identity tabloları (Users, Roles, UserRoles...) otomatik gelir; biz kendi tablolarımızı ekliyoruz.
/// </summary>
public class MesDbContext : IdentityDbContext<AppUser, AppRole, Guid>
{
    public MesDbContext(DbContextOptions<MesDbContext> options) : base(options)
    {
    }

    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    // Güvenlik
    public DbSet<LoginAttempt> LoginAttempts => Set<LoginAttempt>();
    public DbSet<BlockedIpAddress> BlockedIpAddresses => Set<BlockedIpAddress>();
    public DbSet<SecurityEvent> SecurityEvents => Set<SecurityEvent>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<UserAccessGrant> UserAccessGrants => Set<UserAccessGrant>();

    // Üretim
    public DbSet<ProductionLine> Lines => Set<ProductionLine>();
    public DbSet<Machine> Machines => Set<Machine>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Personnel> Personnel => Set<Personnel>();
    public DbSet<Shift> Shifts => Set<Shift>();
    public DbSet<DowntimeReason> DowntimeReasons => Set<DowntimeReason>();
    public DbSet<ProductionRecord> ProductionRecords => Set<ProductionRecord>();
    public DbSet<DowntimeRecord> DowntimeRecords => Set<DowntimeRecord>();
    public DbSet<MonthlyTarget> MonthlyTargets => Set<MonthlyTarget>();
    public DbSet<MachineCapacity> MachineCapacities => Set<MachineCapacity>();
    public DbSet<MachineStart> MachineStarts => Set<MachineStart>();
    public DbSet<Tank> Tanks => Set<Tank>();
    public DbSet<ProductionPlanItem> PlanItems => Set<ProductionPlanItem>();

    // Raporlama
    public DbSet<ReportRecipient> ReportRecipients => Set<ReportRecipient>();
    public DbSet<ReportDispatch> ReportDispatches => Set<ReportDispatch>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        // Önce Identity kendi tablolarını tanımlasın, sonra biz üzerine yazalım.
        base.OnModelCreating(builder);

        // Bu projedeki tüm IEntityTypeConfiguration sınıflarını bulup uygular.
        builder.ApplyConfigurationsFromAssembly(typeof(MesDbContext).Assembly);

        // SQLite'ta "json" kolon tipi yoktur; AuditLog.Details'i metin olarak sakla (demo dağıtımı).
        if (Database.IsSqlite())
        {
            builder.Entity<AuditLog>().Property(a => a.Details).HasColumnType("TEXT");
        }
    }
}
