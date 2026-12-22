using Mes.Application.Account;
using Mes.Application.Common;
using Mes.Application.Production;
using Mes.Infrastructure;
using Mes.Infrastructure.Persistence.Seed;
using Mes.Web.Components;
using Mes.Domain.Authorization;
using Mes.Web.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using System.Net;

var builder = WebApplication.CreateBuilder(args);

// Bulut barındırma (Render/Railway/Fly) dinlenecek portu PORT ortam değişkeniyle verir.
if (Environment.GetEnvironmentVariable("PORT") is { Length: > 0 } listenPort)
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{listenPort}");
}

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Veritabanı + Identity (detaylar Mes.Infrastructure/DependencyInjection.cs içinde)
builder.Services.AddInfrastructure(builder.Configuration);

// Kimlik doğrulama: kim olduğunu bir çerezde (cookie) taşıyoruz.
// Bu kısım HTTP'ye özgü olduğu için Infrastructure'da değil, Web'de duruyor.
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme)
    .AddIdentityCookies();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.HttpOnly = true;                           // JavaScript çereze erişemez (XSS'e karşı)
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;  // sadece HTTPS üzerinden gönderilir
    options.Cookie.SameSite = SameSiteMode.Strict;            // başka sitelerden gelen isteklerde gönderilmez (CSRF'e karşı)
    options.ExpireTimeSpan = TimeSpan.FromHours(8);           // bir vardiya
    options.SlidingExpiration = true;
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";

    // Her istekte: güvenlik damgası + sunucudaki oturum kaydı (çıkış, sonlandırma, hareketsizlik).
    options.Events.OnValidatePrincipal = SessionCookieValidator.ValidateAsync;
});

// Her yetki anahtarı için aynı adla bir politika: [Authorize(Policy = PermissionKeys.UsersManage)]
builder.Services.AddAuthorization(options =>
{
    foreach (var key in PermissionKeys.All)
    {
        options.AddPolicy(key, policy => policy.AddRequirements(new PermissionRequirement(key)));
    }
});
builder.Services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();
builder.Services.AddCascadingAuthenticationState();
// Açık sayfalar (circuit) dakikada bir oturum kaydına karşı kontrol edilir.
builder.Services.AddScoped<AuthenticationStateProvider, SessionRevalidatingAuthenticationStateProvider>();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();

// Çerezleri şifreleyen anahtarlar. Container her güncellemede sıfırdan kurulduğu için kalıcı bir klasörde tutulmalı;
// yoksa her güncellemede herkesin oturumu düşer. Ayar boşsa (geliştirme) varsayılan yer kullanılır.
if (builder.Configuration["DataProtection:KeysPath"] is { Length: > 0 } keysPath)
{
    builder.Services.AddDataProtection().SetApplicationName("Mes").PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}

// İstemci IP'si: X-Forwarded-For SADECE ayarda listelenen reverse proxy'lerden kabul edilir.
// Liste boşsa başlık hiç okunmaz; aksi halde saldırgan sahte başlıkla IP engelini atlatabilirdi.
var trustedProxies = builder.Configuration.GetSection("Security:TrustedProxies").Get<string[]>() ?? [];

// Bulut demo: TLS'i sonlandıran bir proxy (ör. Render) arkasında çalışıyoruz. Proxy IP'leri sabit
// olmadığı için belirli proxy listesi veremeyiz; X-Forwarded-Proto'yu kabul ederiz ki uygulama isteğin
// HTTPS geldiğini bilsin (https yönlendirme döngüsü olmaz, güvenli çerezler doğru çalışır).
var behindTlsProxy = builder.Configuration.GetValue<bool>("Hosting:BehindProxy");

if (trustedProxies.Length > 0)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.KnownNetworks.Clear();
        options.KnownProxies.Clear();
        options.ForwardLimit = 1;
        foreach (var proxy in trustedProxies)
        {
            options.KnownProxies.Add(IPAddress.TryParse(proxy, out var ip)
                ? ip
                : throw new InvalidOperationException($"Security:TrustedProxies içinde geçersiz IP: '{proxy}'"));
        }
    });
}
else if (behindTlsProxy)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.KnownNetworks.Clear();
        options.KnownProxies.Clear();
    });
}

var app = builder.Build();

if (trustedProxies.Length > 0 || behindTlsProxy)
{
    app.UseForwardedHeaders(); // diğer tüm middleware'lerden önce
}

// Yayında (Docker) veritabanı şeması açılışta kurulur/güncellenir. Geliştirmede kapalı: migration elle uygulanır.
if (builder.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await app.Services.MigrateDatabaseAsync();
}

// Başlangıç verisi: sadece "Seed:Enabled" true ise (appsettings.Development.json'da açık).
if (builder.Configuration.GetValue<bool>("Seed:Enabled"))
{
    await app.Services.SeedDatabaseAsync();
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

// Tarayıcıya verilen koruma kuralları (hata sayfaları dahil her yanıtta).
// frame-ancestors / X-Frame-Options: sayfa başka bir siteye gömülemez (clickjacking).
// script-src 'self': sayfaya sızan satır içi betik çalışmaz. Geliştirmede Visual Studio'nun kendi betikleri için gevşektir.
var contentSecurityPolicy = app.Environment.IsDevelopment()
    ? "frame-ancestors 'none'"
    : "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";
app.Use((context, next) =>
{
    context.Response.OnStarting(() =>
    {
        var headers = context.Response.Headers;
        headers.ContentSecurityPolicy = contentSecurityPolicy;
        headers.XFrameOptions = "DENY";
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "same-origin";
        return Task.CompletedTask;
    });
    return next(context);
});

app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

// Çıkış: sadece POST. Anti-forgery token'ı BİLEREK zorunlu değil: token o sayfayı açan kullanıcıya bağlıdır;
// aynı tarayıcıda başka sekmede başka kullanıcıyla girilince ya da oturum sonlandırılınca eski sayfadaki
// "Çıkış" hata sayfasına düşüyordu. Saldırı riski yok: çerez SameSite=Strict olduğu için başka bir site bu isteği
// oturum çereziyle gönderemez; en kötü ihtimalle bile sonuç sadece "çıkış yapılması"dır.
// Oturum zaten düşmüşse de hata vermeden giriş sayfasına gider (RequireAuthorization yok).
app.MapPost("/Account/Logout", async (HttpContext http, IAccountService account) =>
{
    if (http.User.Identity?.IsAuthenticated == true)
    {
        await account.LogoutAsync();
    }

    return Results.LocalRedirect("/Account/Login");
}).DisableAntiforgery();

// Kullanıcı etkileşimi sinyali (wwwroot/js/session-activity.js). İşi cookie doğrulaması yapar:
// istek geldiğinde oturumun son aktivitesi güncellenir. Gövde yok, durum değiştirmez.
app.MapPost("/session/activity", () => Results.NoContent()).RequireAuthorization();

// Açık sayfanın dakikalık "oturumum hâlâ geçerli mi?" sorusu. Aktivite SAYILMAZ (SessionCookieValidator).
app.MapGet(SessionCookieValidator.StatusPath, () => Results.NoContent()).RequireAuthorization();

// Excel raporu indirme. Yetki burada ve serviste kontrol edilir; veri kullanıcının erişim alanına süzülür.
app.MapGet("/reports/export", async (ReportExportKind kind, DateOnly from, DateOnly to, string? machine,
    HttpContext http, AuthenticationStateProvider authState, IReportExportService exports) =>
{
    // Servisler kullanıcıyı Blazor'un AuthenticationStateProvider'ından okur; normal HTTP isteğinde onu biz dolduruyoruz.
    ((IHostEnvironmentAuthenticationStateProvider)authState).SetAuthenticationState(Task.FromResult(new AuthenticationState(http.User)));

    var result = await exports.ExportAsync(kind, from, to, string.IsNullOrWhiteSpace(machine) ? null : machine);
    return result.File is { } file
        ? Results.File(file.Content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", file.FileName)
        : Results.BadRequest(result.Error);
}).RequireAuthorization(PermissionKeys.ReportsView);

app.Run();
