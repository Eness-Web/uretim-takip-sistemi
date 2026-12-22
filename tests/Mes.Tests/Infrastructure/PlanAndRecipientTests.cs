using Mes.Application.Authorization;
using Mes.Application.Production;
using Mes.Domain.Authorization;
using Mes.Domain.Production;
using Mes.Infrastructure.Identity;

namespace Mes.Tests.Infrastructure;

/// <summary>Plan-hedef uyumu, kullanıcı yetkisine bağlı rapor alıcıları ve tank yetkileri.</summary>
public class PlanAndRecipientTests
{
    private readonly ProductionTestBed _bed = new(); // Test Hattı'nın Aralık 2026 hedefi 31.000

    private PlanEditModel Weekly(int week, int quantity) => new()
        { LineId = _bed.LineId, Kind = PlanKind.Weekly, Year = 2026, Month = 12, WeekNumber = week, ProductName = "Ürün", PlannedQuantity = quantity };

    private PlanEditModel Daily(DateOnly day, int quantity) => new()
        { LineId = _bed.LineId, Kind = PlanKind.Daily, Day = day, ProductName = "Ürün", PlannedQuantity = quantity };

    [Fact]
    public async Task Plan_WeeklyPlusDaily_CannotExceedMonthlyTarget()
    {
        var service = _bed.Settings();
        Assert.True((await service.SavePlanItemAsync(Weekly(1, 20_000))).Succeeded);
        Assert.True((await service.SavePlanItemAsync(Daily(new(2026, 12, 23), 10_000))).Succeeded);

        var tooMuch = await service.SavePlanItemAsync(Daily(new(2026, 12, 24), 1_001));
        Assert.Contains("1.000", Assert.Single(tooMuch.Errors)); // kalan miktarı söyler
        Assert.True((await service.SavePlanItemAsync(Daily(new(2026, 12, 24), 1_000))).Succeeded); // tam hedef

        var plan = await service.GetPlanAsync(2026, 12);
        Assert.Equal(31_000, plan.Sum(p => p.PlannedQuantity));
        var day = plan.Single(p => p.StartDate == new DateOnly(2026, 12, 23));
        Assert.Equal((4, day.StartDate), (day.WeekNumber, day.EndDate));
        Assert.Empty(await service.GetPlanAsync(2027, 1));
    }

    [Fact]
    public async Task Plan_EditDoesNotCountItsOwnOldQuantity()
    {
        var service = _bed.Settings();
        await service.SavePlanItemAsync(Weekly(1, 30_000));
        var edit = Weekly(1, 31_000);
        edit.Id = (await service.GetPlanAsync(2026, 12)).Single().Id;
        Assert.True((await service.SavePlanItemAsync(edit)).Succeeded);
    }

    [Fact]
    public async Task Plan_WithoutTargetQuantityOrDay_IsRejected()
    {
        var service = _bed.Settings();
        var noTarget = Weekly(1, 10);
        noTarget.LineId = _bed.OtherLineId;
        Assert.False((await service.SavePlanItemAsync(noTarget)).Succeeded);
        Assert.False((await service.SavePlanItemAsync(Daily(new(2027, 1, 5), 10))).Succeeded); // Ocak hedefi yok

        var noQuantity = Weekly(1, 10);
        noQuantity.PlannedQuantity = null;
        Assert.False((await service.SavePlanItemAsync(noQuantity)).Succeeded);
        var noDay = Daily(new(2026, 12, 1), 10);
        noDay.Day = null;
        Assert.False((await service.SavePlanItemAsync(noDay)).Succeeded);
    }

    [Fact]
    public async Task Target_CannotDropBelowPlan()
    {
        var service = _bed.Settings();
        await service.SavePlanItemAsync(Weekly(1, 20_000));
        Assert.False((await service.SaveTargetsAsync(2026, 12, new Dictionary<int, int?> { [_bed.LineId] = 19_999 })).Succeeded);
        Assert.False((await service.SaveTargetsAsync(2026, 12, new Dictionary<int, int?> { [_bed.LineId] = null })).Succeeded);
        Assert.True((await service.SaveTargetsAsync(2026, 12, new Dictionary<int, int?> { [_bed.LineId] = 20_000 })).Succeeded);
    }

    [Theory]
    [InlineData(2026, 2, 4, 28)]
    [InlineData(2026, 12, 4, 31)]
    [InlineData(2026, 12, 1, 7)]
    public void WeekRange_CoversTheWholeMonth(int year, int month, int week, int lastDay) =>
        Assert.Equal(lastDay, ProductionPlanItem.WeekRange(year, month, week).End.Day);

    /// <summary>Rolü olan bir kullanıcı ekler; <paramref name="lineId"/> boşsa tüm fabrikayı görür.</summary>
    private Guid AddUser(string name, int? lineId, bool canSeeReports = true)
    {
        using var db = _bed.Db.CreateDbContext();
        var user = new AppUser { Id = Guid.NewGuid(), UserName = name, FullName = name };
        var role = new AppRole { Id = Guid.NewGuid(), Name = "Rol " + name };
        db.Users.Add(user);
        db.Roles.Add(role);
        db.UserRoles.Add(new() { UserId = user.Id, RoleId = role.Id });
        if (canSeeReports)
        {
            var permission = db.Permissions.FirstOrDefault(p => p.Key == PermissionKeys.ReportsView);
            if (permission is null)
            {
                permission = new Permission { Key = PermissionKeys.ReportsView, Name = "Rapor", Group = "Rapor" };
                db.Permissions.Add(permission);
                db.SaveChanges();
            }

            db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = permission.Id });
        }

        db.UserAccessGrants.Add(new UserAccessGrant { UserId = user.Id, LineId = lineId });
        db.SaveChanges();
        _bed.Access.ByUser[user.Id] = lineId is { } id ? new AccessScope(false, new HashSet<int> { id }, new HashSet<int>()) : AccessScope.PlantWide;
        return user.Id;
    }

    [Fact]
    public async Task Recipients_GetOnlyTheirOwnLines_InReportAndPlan()
    {
        var service = _bed.Settings();
        Assert.True((await service.SaveRecipientAsync(new RecipientEditModel { UserId = AddUser("Müdür", null), Email = "mudur@example.com" })).Succeeded);
        Assert.True((await service.SaveRecipientAsync(new RecipientEditModel { UserId = AddUser("Mühendis", _bed.OtherLineId), Email = "muhendis@example.com" })).Succeeded);
        await service.SavePlanItemAsync(Weekly(3, 5_000));

        Assert.True((await _bed.Mailer().SendNowAsync(ReportPeriod.WeekOf(new(2026, 12, 21)))).Succeeded);
        var all = _bed.Email.Sent.Single(m => m.To.Contains("mudur@example.com")).HtmlBody;
        var own = _bed.Email.Sent.Single(m => m.To.Contains("muhendis@example.com")).HtmlBody;
        Assert.Contains("TEST HATTI", System.Net.WebUtility.HtmlDecode(all));
        Assert.Contains("5.000 adet", all); // 3. hafta (15-21 Aralık) 21'ine değiyor
        Assert.DoesNotContain("TEST HATTI", System.Net.WebUtility.HtmlDecode(own));
        Assert.Contains("DİĞER HAT", System.Net.WebUtility.HtmlDecode(own));
        Assert.DoesNotContain("5.000 adet", own);

        _bed.Email.Sent.Clear();
        Assert.True((await _bed.Mailer().SendPlanAsync(new(2026, 12, 1), new(2026, 12, 31))).Succeeded);
        Assert.Equal("mudur@example.com", Assert.Single(Assert.Single(_bed.Email.Sent).To)); // diğer hattın planı yok
    }

    [Fact]
    public async Task Recipient_NeedsReportPermissionAndValidEmail()
    {
        var service = _bed.Settings();
        var noPermission = AddUser("Operatör", null, canSeeReports: false);
        var ok = AddUser("Müdür", _bed.LineId);

        Assert.DoesNotContain(await service.GetRecipientUsersAsync(), u => u.Id == noPermission);
        Assert.False((await service.SaveRecipientAsync(new RecipientEditModel { UserId = noPermission, Email = "a@example.com" })).Succeeded);
        Assert.False((await service.SaveRecipientAsync(new RecipientEditModel { UserId = ok, Email = "bozuk" })).Succeeded);
        Assert.True((await service.SaveRecipientAsync(new RecipientEditModel { UserId = ok, Email = "a@example.com" })).Succeeded);
        Assert.Equal("Test Hattı", (await service.GetRecipientsAsync()).Single().User!.ScopeText);
    }

    [Fact]
    public async Task RecipientWithoutUser_GetsNothing_AndOneBadAddressDoesNotStopOthers()
    {
        using (var db = _bed.Db.CreateDbContext())
        {
            db.ReportRecipients.Add(new ReportRecipient { FullName = "Eski kayıt", Email = "eski@example.com" });
            db.SaveChanges();
        }

        var period = ReportPeriod.WeekOf(new(2026, 12, 21));
        Assert.False((await _bed.Mailer().SendNowAsync(period)).Succeeded);
        Assert.Empty(_bed.Email.Sent);

        var service = _bed.Settings();
        await service.SaveRecipientAsync(new RecipientEditModel { UserId = AddUser("Bir", null), Email = "bozuk@example.com" });
        await service.SaveRecipientAsync(new RecipientEditModel { UserId = AddUser("İki", null), Email = "iki@example.com" });
        _bed.Email.FailFor = "bozuk@example.com";

        var result = await _bed.Mailer().SendNowAsync(period);
        Assert.Contains("bozuk@example.com", Assert.Single(result.Errors));
        Assert.Contains("iki@example.com", Assert.Single(_bed.Email.Sent).To);
    }

    [Fact]
    public async Task TestMail_GoesToTheGivenAddress_OnlyWhenRealSendingIsOn()
    {
        Assert.False((await _bed.Mailer().SendTestAsync("")).Succeeded);
        Assert.False((await _bed.Mailer().SendTestAsync("a@test.local, b@test.local")).Succeeded);
        Assert.True((await _bed.Mailer().SendTestAsync(" deneme@test.local ")).Succeeded);
        Assert.Equal(["deneme@test.local"], Assert.Single(_bed.Email.Sent).To);

        _bed.Email.FailFor = "deneme@test.local";
        Assert.False((await _bed.Mailer().SendTestAsync("deneme@test.local")).Succeeded);

        _bed.Email.FailFor = null;
        _bed.Email.Status = new(false, "gonderen@test.local", null);
        Assert.False((await _bed.Mailer().SendTestAsync("deneme@test.local")).Succeeded);
        Assert.Single(_bed.Email.Sent);
    }

    [Fact]
    public async Task Tanks_ViewAndUpdate_DependOnRolePermissions()
    {
        int id;
        using (var db = _bed.Db.CreateDbContext())
        {
            var tank = new Tank { Name = "Tank", CapacityKg = 1000, CurrentKg = 10, UpdatedByName = "x" };
            db.Tanks.Add(tank);
            db.SaveChanges();
            id = tank.Id;
        }

        var edit = new TankEditModel { Id = id, CapacityKg = 1000, CurrentKg = 500, PressureBar = 10 };
        await Assert.ThrowsAnyAsync<Exception>(() => _bed.TanksWith(PermissionKeys.ProductionView).GetAllAsync());
        Assert.Single(await _bed.TanksWith(PermissionKeys.TanksView).GetAllAsync());
        Assert.False((await _bed.TanksWith(PermissionKeys.TanksView).UpdateAsync(edit)).Succeeded);
        Assert.True((await _bed.TanksWith(PermissionKeys.TanksView, PermissionKeys.TanksManage).UpdateAsync(edit)).Succeeded);
    }
}
