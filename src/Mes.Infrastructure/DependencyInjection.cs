using System.Security.Claims;
using Mes.Application.Account;
using Mes.Application.Auditing;
using Mes.Application.Authorization;
using Mes.Application.Common;
using Mes.Application.Roles;
using Mes.Application.Production;
using Mes.Application.Reporting;
using Mes.Infrastructure.Common;
using Mes.Infrastructure.Email;
using Mes.Infrastructure.Production;
using Mes.Infrastructure.Reporting;
using Mes.Application.Users;
using Mes.Infrastructure.Auditing;
using Mes.Infrastructure.Authorization;
using Mes.Infrastructure.Identity;
using Mes.Infrastructure.Persistence;
using Mes.Infrastructure.Persistence.Seed;
using Mes.Infrastructure.Security;
using Mes.Application.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Mes.Infrastructure;

/// <summary>
/// Infrastructure katmanının tüm servis kayıtları burada toplanır.
/// Program.cs sadece builder.Services.AddInfrastructure(...) der; MySQL'i, Identity'yi
/// nasıl kurduğumuzun detayını bilmez.
/// </summary>
public static class DependencyInjection
{
    // Kurduğumuz sunucu sürümü. AutoDetect yerine sabit veriyoruz: AutoDetect,
    // migration oluştururken bile veritabanına bağlanmaya çalışır.
    private static readonly MySqlServerVersion ServerVersion = new(new Version(8, 4, 9));

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("MesDb")
            ?? throw new InvalidOperationException(
                "'MesDb' bağlantı cümlesi bulunamadı. Geliştirmede dotnet user-secrets ile ayarlanmalı.");

        // Sağlayıcı: varsayılan MySQL (yerel/Docker). Ücretsiz tek-kapsayıcı demo için "sqlite".
        var provider = configuration.GetValue<string>("Database:Provider") ?? "mysql";

        // Factory: Blazor Server bileşenleri ve servisler kısa ömürlü context açabilsin.
        // Identity'nin store'ları hâlâ scoped bir MesDbContext istediği için onu da factory'den üretiyoruz.
        services.AddDbContextFactory<MesDbContext>(options =>
        {
            if (provider.Equals("sqlite", StringComparison.OrdinalIgnoreCase))
            {
                options.UseSqlite(connectionString);
            }
            else
            {
                options.UseMySql(connectionString, ServerVersion);
            }
        });
        services.AddScoped(sp => sp.GetRequiredService<IDbContextFactory<MesDbContext>>().CreateDbContext());

        services.TryAddSingleton(TimeProvider.System);
        services.Configure<PlantOptions>(configuration.GetSection(PlantOptions.SectionName));
        services.AddSingleton<IPlantClock, PlantClock>();
        services.AddScoped<IPermissionService, PermissionService>();
        services.AddScoped<IAuditLogger, AuditLogger>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IRoleService, RoleService>();
        services.AddScoped<IAuditLogQuery, AuditLogQuery>();

        // Güvenlik: giriş denemeleri, IP engelleri
        services.Configure<SecurityOptions>(configuration.GetSection(SecurityOptions.SectionName));
        services.AddScoped<LoginThrottle>();
        services.AddScoped<IUserSessionService, UserSessionService>();
        services.AddScoped<IUserAccessService, UserAccessService>();
        services.AddSingleton<IPasswordGenerator, PasswordGenerator>();
        services.AddScoped<ISecurityAdminService, SecurityAdminService>();

        // Üretim
        services.AddScoped<PermissionGuard>();
        services.AddScoped<ProductionStats>();
        services.AddSingleton<IProductionNotifier, ProductionNotifier>(); // operatör ve panolar aynı nesneyi paylaşır
        services.AddScoped<ProductionReportBuilder>();
        services.AddScoped<IOperatorService, OperatorService>();
        services.AddScoped<IProductionDashboardService, ProductionDashboardService>();
        services.AddScoped<IProductionReportService, ProductionReportService>();
        services.AddScoped<IReportExportService, ReportExportService>();
        services.AddScoped<IProductionSettingsService, ProductionSettingsService>();
        services.AddScoped<ICapacityService, CapacityService>();
        services.AddScoped<IPersonnelService, PersonnelService>();
        services.AddScoped<ITankService, TankService>();

        // Raporlama ve e-posta
        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));
        services.Configure<ReportOptions>(configuration.GetSection(ReportOptions.SectionName));
        services.AddSingleton<IEmailSender, EmailSender>();
        services.AddSingleton<IReportEmailBuilder, ReportEmailBuilder>();
        services.AddScoped<IReportMailer, ReportMailer>();
        services.AddHostedService<ReportScheduler>();

        services.AddIdentityCore<AppUser>(IdentitySettings.Apply)
            .AddRoles<AppRole>()
            .AddEntityFrameworkStores<MesDbContext>()
            .AddSignInManager<AppSignInManager>()
            .AddClaimsPrincipalFactory<AppUserClaimsPrincipalFactory>()
            .AddErrorDescriber<TurkishIdentityErrorDescriber>()
            .AddDefaultTokenProviders();

        // Oturum açıkken pasife alınan kullanıcı en geç 1 dakika içinde atılsın:
        // çerez bu aralıkla veritabanındaki SecurityStamp'e karşı yeniden doğrulanır.
        services.Configure<SecurityStampValidatorOptions>(o =>
        {
            o.ValidationInterval = TimeSpan.FromMinutes(1);

            // Damga doğrulanınca principal yeniden üretilir; ekstra claim'ler düşer.
            // Oturum numarasını yeni principal'a taşı, yoksa kullanıcı her dakika atılırdı.
            o.OnRefreshingPrincipal = context =>
            {
                var sid = context.CurrentPrincipal?.FindFirst(SessionClaimTypes.SessionId);
                if (sid is not null && context.NewPrincipal?.Identity is ClaimsIdentity identity)
                {
                    identity.AddClaim(new Claim(sid.Type, sid.Value));
                }

                return Task.CompletedTask;
            };
        });

        // Seed: "Seed" bölümünü SeedOptions sınıfına bağla, seeder'ı kaydet.
        services.Configure<SeedOptions>(configuration.GetSection(SeedOptions.SectionName));
        services.AddScoped<DatabaseSeeder>();
        services.AddScoped<ProductionSeeder>();

        return services;
    }
}
