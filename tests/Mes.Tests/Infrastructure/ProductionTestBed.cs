using Mes.Application.Authorization;
using Mes.Application.Common;
using Mes.Application.Reporting;
using Mes.Domain.Production;
using Mes.Infrastructure.Auditing;
using Mes.Infrastructure.Authorization;
using Mes.Infrastructure.Persistence;
using Mes.Infrastructure.Production;
using Mes.Infrastructure.Reporting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Mes.Tests.Infrastructure;

/// <summary>Sabit "şimdi" döndüren fabrika saati (UTC = yerel, hesaplar kolay takip edilsin).</summary>
internal sealed class FakePlantClock(DateTime localNow) : IPlantClock
{
    public DateTime LocalNowValue { get; set; } = localNow;
    public DateTime UtcNow => DateTime.SpecifyKind(LocalNowValue, DateTimeKind.Utc);
    public DateTime LocalNow => LocalNowValue;
    public DateOnly Today => DateOnly.FromDateTime(LocalNowValue);
    public DateTime ToLocal(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Unspecified);
    public DateTime ToUtc(DateTime local) => DateTime.SpecifyKind(local, DateTimeKind.Utc);
}

/// <summary>Testte erişim alanı elle verilir (varsayılan: tüm fabrika).</summary>
internal sealed class FakeUserAccess : IUserAccessService
{
    public AccessScope Scope { get; set; } = AccessScope.PlantWide;

    public Task<AccessScope> GetCurrentAsync() => Task.FromResult(Scope);
    public Dictionary<Guid, AccessScope> ByUser { get; } = [];
    public Task<AccessScope> GetAsync(Guid userId) => Task.FromResult(ByUser.GetValueOrDefault(userId, Scope));
    public Task<UserAccessModel> GetModelAsync(Guid userId) => Task.FromResult(new UserAccessModel());
    public Task<OperationResult> SaveAsync(Guid userId, UserAccessModel model) => Task.FromResult(OperationResult.Ok());
}

internal sealed class FakeEmailSender : IEmailSender
{
    public List<EmailMessage> Sent { get; } = [];

    public EmailStatus Status { get; set; } = new(true, "gonderen@test.local", null);

    /// <summary>Bu adrese gönderim hata verir.</summary>
    public string? FailFor { get; set; }

    public Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        if (message.To.Contains(FailFor)) throw new System.Net.Mail.SmtpException("test");
        Sent.Add(message);
        return Task.CompletedTask;
    }
}

/// <summary>Üretim testleri için ortak kurulum: 1 hat, 2 makine, 1 ürün, 3 vardiya, hedef.</summary>
internal sealed class ProductionTestBed
{
    public static readonly DateTime Now = new(2026, 12, 21, 10, 0, 0); // Pazartesi, sabah vardiyası

    public TestDbFactory Db { get; } = new();
    public FakePermissions Permissions { get; } = new();
    public Guid OperatorId { get; } = Guid.NewGuid();
    public FakePlantClock Clock { get; } = new(Now);
    public FakeEmailSender Email { get; } = new();
    public FakeUserAccess Access { get; } = new();
    public ProductionNotifier Notifier { get; } = new(NullLogger<ProductionNotifier>.Instance);

    public int LineId { get; }
    public int OtherLineId { get; }
    public int ProductId { get; }
    public int OtherLineProductId { get; }
    public int MachineId { get; }
    public int ReasonId { get; }
    public int PersonnelId { get; }

    /// <summary>Test saatine göre o an çalışan vardiya.</summary>
    public int ShiftId
    {
        get
        {
            using var db = Db.CreateDbContext();
            return ShiftSchedule.Current(db.Shifts.ToList(), Clock.LocalNow)!.Value.Shift.Id;
        }
    }

    public ProductionTestBed()
    {
        using var db = Db.CreateDbContext();
        db.Shifts.AddRange(
            new Shift { Name = "Sabah", Start = new(8, 0), End = new(16, 0), SortOrder = 1 },
            new Shift { Name = "Akşam", Start = new(16, 0), End = new(0, 0), SortOrder = 2 },
            new Shift { Name = "Gece", Start = new(0, 0), End = new(8, 0), SortOrder = 3 });

        var line = new ProductionLine { Code = "T", Name = "Test Hattı", Machines = [new Machine { Name = "T1 Dolum", Type = MachineType.Filling }, new Machine { Name = "T2 Paket", Type = MachineType.Packing }] };
        var other = new ProductionLine { Code = "U", Name = "Diğer Hat" };
        db.Lines.AddRange(line, other);
        var reason = new DowntimeReason { Name = "Mekanik arıza" };
        db.DowntimeReasons.Add(reason);
        var person = new Personnel { FullName = "Test Personeli" };
        db.Personnel.Add(person);
        db.SaveChanges();

        var product = new Product { Code = "P1", Name = "Test Ürünü", LineId = line.Id, IdealRatePerHour = 1000 };
        var otherProduct = new Product { Code = "P2", Name = "Diğer Ürün", LineId = other.Id, IdealRatePerHour = 1000 };
        db.Products.AddRange(product, otherProduct);
        db.MonthlyTargets.Add(new MonthlyTarget { LineId = line.Id, Year = 2026, Month = 12, TargetQuantity = 31_000 }); // günde 1000
        db.SaveChanges();

        // Dolum vardiyada 8000 adet, paketleme 300 koli çıkarabilir.
        db.MachineCapacities.AddRange(
            new MachineCapacity { MachineId = line.Machines[0].Id, ProductId = product.Id, CapacityPerShift = 8000, Unit = CountUnit.Piece },
            new MachineCapacity { MachineId = line.Machines[1].Id, ProductId = product.Id, CapacityPerShift = 300, Unit = CountUnit.Case });
        db.SaveChanges();

        LineId = line.Id;
        OtherLineId = other.Id;
        ProductId = product.Id;
        OtherLineProductId = otherProduct.Id;
        MachineId = line.Machines[0].Id;
        PackMachineId = line.Machines[1].Id;
        ReasonId = reason.Id;
        PersonnelId = person.Id;
    }

    public int PackMachineId { get; }

    public PermissionGuard Guard(Guid? userId = null) => new(Permissions, new FakeCurrentUser(userId ?? OperatorId));

    public AuditLogger Audit() => new(Db, TimeProvider.System);

    public OperatorService Operator(Guid? userId = null) => new(Db, Guard(userId), Clock, Audit(), Access, Notifier);

    /// <summary>Sadece verilen yetkilere sahip kullanıcıyla operatör servisi.</summary>
    public OperatorService OperatorWith(params string[] permissionKeys) =>
        new(Db, new PermissionGuard(new OnlyPermissions(permissionKeys), new FakeCurrentUser(OperatorId)), Clock, Audit(), Access, Notifier);

    public ProductionSettingsService Settings() => new(Db, Guard(), Audit(), Clock);

    /// <summary>Sadece verilen yetkilere sahip kullanıcıyla tank servisi.</summary>
    public TankService TanksWith(params string[] permissionKeys) =>
        new(Db, new PermissionGuard(new OnlyPermissions(permissionKeys), new FakeCurrentUser(OperatorId)), Audit(), Clock);

    public PersonnelService Personnel() => new(Db, Guard(), Audit());

    public ProductionDashboardService Dashboard() => new(Db, Guard(), Clock, new ProductionStats(Clock), Access);

    public ReportExportService Exports() => new(Db, Guard(), new ProductionStats(Clock), Access, Clock);

    public ProductionReportBuilder ReportBuilder() => new(new ProductionStats(Clock));

    public ReportMailer Mailer() => new(Db, ReportBuilder(),
        new ReportEmailBuilder(Options.Create(new ReportOptions())), Email, Audit(), Clock, Guard(), Permissions, Access, NullLogger<ReportMailer>.Instance);
}

/// <summary>Sadece verilen yetkilere sahip sahte kullanıcı.</summary>
internal sealed class OnlyPermissions(params string[] keys) : IPermissionService
{
    public Task<bool> HasPermissionAsync(Guid userId, string permissionKey, CancellationToken ct = default) =>
        Task.FromResult(keys.Contains(permissionKey));

    public Task<IReadOnlySet<string>> GetPermissionsForUserAsync(Guid userId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlySet<string>>(keys.ToHashSet());

    public Task<IReadOnlySet<string>> GetPermissionsForRolesAsync(IReadOnlyCollection<Guid> roleIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlySet<string>>(new HashSet<string>());
}