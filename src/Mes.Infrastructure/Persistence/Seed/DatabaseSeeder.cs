using Mes.Domain.Authorization;
using Mes.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Mes.Infrastructure.Persistence.Seed;

/// <summary>
/// Başlangıç verisini yükler: yetkiler, örnek roller, örnek kullanıcılar ve erişim alanları.
/// Her metot "idempotent": kaç kez çalışırsa çalışsın aynı sonucu verir; var olanı tekrar eklemez, sadece eksiği tamamlar.
/// </summary>
internal sealed class DatabaseSeeder
{
    // Seed verisindeki rol adları: kod bunlara göre KARAR VERMEZ, sadece ilk kurulumda oluşturur.
    // Yönetici sonradan adlarını değiştirebilir veya yeni roller ekleyebilir.
    private const string AdminRoleName = "Sistem Yöneticisi";
    private const string OperatorRoleName = "Operatör";
    private const string ShiftLeadRoleName = "Vardiya Amiri";
    private const string DirectorRoleName = "Fabrika Direktörü";
    private const string EngineerRoleName = "Hat Mühendisi";

    internal const string EngineerRoleDescription = "Hattından sorumlu mühendis: geçmiş kayıtları düzeltir ve siler (demo).";

    private const string AdminUserName = "yonetici";

    // Portfolyo demosu için herkese açık örnek hesap ve rolü.
    private const string SampleRoleName = "Demo İzleyici";
    private const string SampleUserName = "ornek";

    // Bu çalıştırmada tabloya İLK KEZ eklenen yetkiler (yeni sürümle gelen yetki).
    private HashSet<string> _newPermissionKeys = [];
    private const string LegacyDemoOperatorName = "operator";

    private readonly MesDbContext _db;
    private readonly UserManager<AppUser> _userManager;
    private readonly RoleManager<AppRole> _roleManager;
    private readonly SeedOptions _options;
    private readonly ILogger<DatabaseSeeder> _logger;

    public DatabaseSeeder(
        MesDbContext db,
        UserManager<AppUser> userManager,
        RoleManager<AppRole> roleManager,
        IOptions<SeedOptions> options,
        ILogger<DatabaseSeeder> logger)
    {
        _db = db;
        _userManager = userManager;
        _roleManager = roleManager;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>
    /// Hatlar/makineler (ProductionSeeder) bu metottan ÖNCE oluşmuş olmalı: makine hesapları onlara bağlanır.
    /// </summary>
    /// <returns>Makine Id → o makinenin hesabı (sahte üretim geçmişi bu adla yazılır).</returns>
    public async Task<IReadOnlyDictionary<int, (Guid UserId, string Name)>> SeedAsync()
    {
        _newPermissionKeys = await SeedPermissionsAsync();

        var adminRole = await EnsureRoleAsync(AdminRoleName, "Tüm yetkilere sahip yönetici (demo).", PermissionKeys.All);

        // Operatör ekranı vardiya boyunca açık kalır: hareketsizlik süre sınırı yok.
        var operatorRole = await EnsureRoleAsync(OperatorRoleName, "Makine operatörü: sadece atandığı makinede kayıt girer (demo).",
            [PermissionKeys.ProductionView, PermissionKeys.ProductionRecord, PermissionKeys.SessionNoIdleTimeout]);

        var directorRole = await EnsureRoleAsync(DirectorRoleName, "Fabrikanın tüm üretimini izleyen direktör (demo).",
            [PermissionKeys.ProductionView, PermissionKeys.ReportsView, PermissionKeys.TanksView, PermissionKeys.SessionNoIdleTimeout]);

        // Hat mühendisi geçmiş vardiyaları düzeltir ve kayıt siler (iptal); operatör sadece kendi vardiyasını düzeltir.
        // Silme yetkisi rol ekranından ("Üretim kayıtlarını sil") istenen role verilip alınabilir.
        var engineerRole = await EnsureRoleAsync(EngineerRoleName, EngineerRoleDescription,
            [PermissionKeys.ProductionView, PermissionKeys.ProductionRecord, PermissionKeys.ProductionEditPast, PermissionKeys.ProductionDelete,
             PermissionKeys.ReportsView, PermissionKeys.TanksView]);

        // Elle deneme hesabı: yetkileri kısmi olan bir rol, "sadece bazı yetkiler" durumunu görmek için.
        var shiftLeadRole = await EnsureRoleAsync(ShiftLeadRoleName, "Vardiyayı yöneten amir (demo).",
            [PermissionKeys.ProductionView, PermissionKeys.ProductionRecord, PermissionKeys.ReportsView, PermissionKeys.UsersView,
             PermissionKeys.TanksView]);

        // Portfolyo demosu için herkese açık örnek hesap: tüm ekranları görür (operatör ve yönetim dahil),
        // ama silme/geçmişi düzeltme ve kullanıcı/rol/güvenlik/tank/kapasite yönetimi YOK.
        var sampleRole = await EnsureRoleAsync(SampleRoleName,
            "Portfolyo demosu için örnek hesap: tüm ekranları görür, kalıcı değişiklik yapmaz (demo).",
            [PermissionKeys.ProductionView, PermissionKeys.ReportsView, PermissionKeys.TanksView,
             PermissionKeys.UsersView, PermissionKeys.RolesView, PermissionKeys.SecurityView, PermissionKeys.AuditLogView,
             PermissionKeys.ProductionRecord, PermissionKeys.ProductionManage, PermissionKeys.SessionNoIdleTimeout]);

        var lines = await _db.Lines.AsNoTracking().Include(l => l.Machines).OrderBy(l => l.SortOrder).ToListAsync();
        var firstLine = lines.FirstOrDefault();

        // Varsayılan yöneticiyi SADECE sistemde hiç yönetici yoksa oluştur.
        // Yönetici hesabının adı panelden değiştirildiyse (ör. "yonetici" -> başka ad),
        // seed aynı şifreyle ikinci bir yönetici hesabı AÇMASIN.
        if ((await _userManager.GetUsersInRoleAsync(adminRole.Name!)).Count == 0)
        {
            await EnsureUserAsync(AdminUserName, "Demo Yönetici", _options.AdminPassword, adminRole, PlantWide());
        }

        await EnsureUserAsync(SampleUserName, "Örnek Kullanıcı", _options.SamplePassword, sampleRole, PlantWide());
        await EnsureUserAsync("deneme", "Deneme Kullanıcı", _options.TestUserPassword, shiftLeadRole, PlantWide());
        await EnsureUserAsync("direktor", "Fabrika Direktörü", _options.TestUserPassword, directorRole, PlantWide());
        if (firstLine is not null)
        {
            await EnsureUserAsync("muhendis", $"{firstLine.Name} Mühendisi", _options.TestUserPassword, engineerRole,
                [new UserAccessGrant { LineId = firstLine.Id }]);
        }

        // Her makinenin kendi hesabı: AMakine1 = A Hattı / Makine 1. Sadece o makineyi görür.
        var machineAccounts = new Dictionary<int, (Guid, string)>();
        foreach (var line in lines)
        {
            foreach (var machine in line.Machines.Where(m => m.IsActive).OrderBy(m => m.SortOrder))
            {
                var user = await EnsureUserAsync($"{line.Code}Makine{machine.SortOrder}", $"{line.Name} {machine.Name}",
                    _options.OperatorPassword, operatorRole, [new UserAccessGrant { MachineId = machine.Id }]);
                if (user is not null)
                {
                    machineAccounts[machine.Id] = (user.Id, user.FullName);
                }
            }
        }

        await DeactivateLegacyDemoOperatorAsync();
        return machineAccounts;
    }

    private static List<UserAccessGrant> PlantWide() => [new UserAccessGrant()];

    /// <summary>PermissionCatalog'daki her yetkinin tabloda olmasını sağlar; adı değiştiyse günceller.</summary>
    /// <returns>Tabloya ilk kez eklenen yetki anahtarları.</returns>
    private async Task<HashSet<string>> SeedPermissionsAsync()
    {
        var existing = await _db.Permissions.ToDictionaryAsync(p => p.Key);
        var added = new HashSet<string>();

        foreach (var def in PermissionCatalog.All)
        {
            if (existing.TryGetValue(def.Key, out var permission))
            {
                permission.Name = def.Name;
                permission.Group = def.Group;
                permission.Description = def.Description;
            }
            else
            {
                _db.Permissions.Add(new Permission
                {
                    Key = def.Key,
                    Name = def.Name,
                    Group = def.Group,
                    Description = def.Description
                });
                added.Add(def.Key);
            }
        }

        await _db.SaveChangesAsync();
        return added;
    }

    /// <summary>
    /// Rol yoksa oluşturur ve yetkilerini verir. Rol zaten varsa sadece YENİ çıkan yetkileri ekler:
    /// yönetici rol ekranından bir yetkiyi kaldırdıysa seed onu her açılışta geri vermez (son söz rol ekranında).
    /// </summary>
    private async Task<AppRole> EnsureRoleAsync(string name, string description, IEnumerable<string> permissionKeys)
    {
        var role = await _roleManager.FindByNameAsync(name);
        var keys = permissionKeys.ToList();
        if (role is null)
        {
            role = new AppRole { Name = name, Description = description };
            ThrowIfFailed(await _roleManager.CreateAsync(role), $"'{name}' rolü oluşturulamadı");
        }
        else
        {
            keys = keys.Where(_newPermissionKeys.Contains).ToList();
        }

        var wantedIds = await _db.Permissions
            .Where(p => keys.Contains(p.Key))
            .Select(p => p.Id)
            .ToListAsync();

        var currentIds = await _db.RolePermissions
            .Where(rp => rp.RoleId == role.Id)
            .Select(rp => rp.PermissionId)
            .ToListAsync();

        foreach (var permissionId in wantedIds.Except(currentIds))
        {
            _db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = permissionId });
        }

        await _db.SaveChangesAsync();
        return role;
    }

    /// <summary>
    /// Kullanıcı yoksa oluşturur ve verilen erişim alanını SADECE oluşturma anında atar.
    /// Kullanıcı zaten varsa erişim alanına hiç dokunmaz: yönetici panelden tüm erişimi
    /// kaldırdıysa, yeniden başlatınca seed onu geri getirmesin.
    /// </summary>
    private async Task<AppUser?> EnsureUserAsync(string userName, string fullName, string? password, AppRole role, List<UserAccessGrant> grants)
    {
        var user = await _userManager.FindByNameAsync(userName);
        var created = false;
        if (user is null)
        {
            if (string.IsNullOrWhiteSpace(password))
            {
                // Şifre yoksa kullanıcıyı kodda uydurulmuş bir şifreyle OLUŞTURMUYORUZ.
                _logger.LogWarning("Örnek kullanıcı {UserName} oluşturulmadı: Seed şifresi ayarlanmamış (user-secrets).", userName);
                return null;
            }

            user = new AppUser
            {
                UserName = userName,
                FullName = fullName,
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            };

            // UserManager şifreyi hash'leyerek kaydeder; düz metin veritabanına hiç gitmez.
            ThrowIfFailed(await _userManager.CreateAsync(user, password), $"'{userName}' oluşturulamadı");
            ThrowIfFailed(await _userManager.AddToRoleAsync(user, role.Name!), $"'{userName}' role eklenemedi");
            _logger.LogInformation("Örnek kullanıcı oluşturuldu: {UserName}", userName);
            created = true;
        }

        if (created)
        {
            foreach (var grant in grants)
            {
                grant.UserId = user.Id;
                _db.UserAccessGrants.Add(grant);
            }

            await _db.SaveChangesAsync();
        }

        return user;
    }

    /// <summary>
    /// Eski tek "Demo Operatör" hesabının yerini makine hesapları aldı. Kullanıcı silinmez (kural), pasife alınır;
    /// geçmiş kayıtlarda adı kalır.
    /// </summary>
    private async Task DeactivateLegacyDemoOperatorAsync()
    {
        var legacy = await _userManager.FindByNameAsync(LegacyDemoOperatorName);
        if (legacy is { IsActive: true })
        {
            legacy.IsActive = false;
            await _userManager.UpdateAsync(legacy);
            await _userManager.UpdateSecurityStampAsync(legacy);
        }
    }

    private static void ThrowIfFailed(IdentityResult result, string message)
    {
        if (!result.Succeeded)
        {
            var errors = string.Join("; ", result.Errors.Select(e => e.Description));
            throw new InvalidOperationException($"{message}: {errors}");
        }
    }
}
