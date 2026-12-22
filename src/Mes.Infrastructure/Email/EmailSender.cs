using System.Net;
using System.Net.Mail;
using Mes.Application.Reporting;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Mes.Infrastructure.Email;

public sealed class EmailOptions
{
    public const string SectionName = "Email";

    /// <summary>"Pickup": e-postalar .eml dosyası olarak klasöre yazılır (demo/geliştirme). "Smtp": gerçek gönderim.</summary>
    public string Mode { get; set; } = "Pickup";

    /// <summary>Pickup klasörü; göreli ise uygulama klasörüne göre.</summary>
    public string PickupDirectory { get; set; } = "App_Data/mail";

    public string From { get; set; } = "mes-demo@example.com";
    public string FromName { get; set; } = "Üretim Takip Sistemi";

    // SMTP ayarları: şifre ASLA appsettings'e yazılmaz; user-secrets (tools/smtp-ayarla.ps1) veya ortam değişkeni (Email__SmtpPassword).
    public string? SmtpHost { get; set; }
    public int SmtpPort { get; set; } = 587;
    public bool SmtpUseSsl { get; set; } = true;
    public string? SmtpUser { get; set; }
    public string? SmtpPassword { get; set; }

    public bool IsSmtp => string.Equals(Mode, "Smtp", StringComparison.OrdinalIgnoreCase);

    /// <summary>Gerçek gönderimi engelleyen eksik ayar; yoksa null.</summary>
    public string? Problem() =>
        !IsSmtp ? null
        : string.IsNullOrWhiteSpace(SmtpHost) ? "SMTP sunucusu yazılmamış (Email:SmtpHost)."
        : SmtpPort == 465 ? "465 portu desteklenmiyor; 587 kullanın (Email:SmtpPort)."
        : !MailAddress.TryCreate(From, out var from) || from.Host.Equals("example.com", StringComparison.OrdinalIgnoreCase)
            ? "Gönderen adresi yazılmamış (Email:From)."
        : !string.IsNullOrEmpty(SmtpUser) && string.IsNullOrEmpty(SmtpPassword) ? "SMTP şifresi girilmemiş (Email:SmtpPassword)."
        : null;
}

/// <summary>
/// .NET'in yerleşik SmtpClient'ı ile gönderim. Pickup modunda aynı sınıf e-postayı ağa göndermek yerine
/// .eml dosyası olarak yazar: demo ortamında yanlışlıkla kimseye e-posta gitmez, dosya Outlook ile açılıp görülebilir.
/// </summary>
internal sealed class EmailSender : IEmailSender
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly IOptionsMonitor<EmailOptions> _options; // Monitor: ayar değişince yeniden başlatma gerekmez
    private readonly string _contentRoot;
    private readonly ILogger<EmailSender> _logger;

    public EmailSender(IOptionsMonitor<EmailOptions> options, IHostEnvironment env, ILogger<EmailSender> logger)
    {
        _options = options;
        _contentRoot = env.ContentRootPath;
        _logger = logger;
    }

    public EmailStatus Status
    {
        get
        {
            var options = _options.CurrentValue;
            return new EmailStatus(options.IsSmtp, options.From, options.Problem());
        }
    }

    public async Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        var options = _options.CurrentValue;
        if (options.Problem() is { } problem) throw new InvalidOperationException(problem);

        using var mail = new MailMessage
        {
            From = new MailAddress(options.From, options.FromName),
            Subject = message.Subject,
            Body = message.HtmlBody,
            IsBodyHtml = true,
            BodyEncoding = System.Text.Encoding.UTF8,
            SubjectEncoding = System.Text.Encoding.UTF8
        };

        // Tek alıcı "Kime" alanında görünür. Birden fazlaysa birbirlerini görmesinler.
        var recipients = message.To.Count == 1 ? mail.To : mail.Bcc;
        foreach (var to in message.To)
        {
            recipients.Add(to);
        }

        using var client = CreateClient(options);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Timeout);
        try
        {
            await client.SendMailAsync(mail, limit.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new SmtpException(SmtpStatusCode.GeneralFailure, "SMTP sunucusu zamanında yanıt vermedi.");
        }

        _logger.LogInformation("E-posta gönderildi ({Mode}): {Subject}, {Count} alıcı", options.Mode, message.Subject, message.To.Count);
    }

    private SmtpClient CreateClient(EmailOptions options)
    {
        if (options.IsSmtp)
        {
            return new SmtpClient(options.SmtpHost, options.SmtpPort)
            {
                EnableSsl = options.SmtpUseSsl,
                Credentials = string.IsNullOrEmpty(options.SmtpUser)
                    ? null
                    : new NetworkCredential(options.SmtpUser, options.SmtpPassword)
            };
        }

        var directory = Path.GetFullPath(Path.Combine(_contentRoot, options.PickupDirectory));
        Directory.CreateDirectory(directory);
        return new SmtpClient
        {
            DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory,
            PickupDirectoryLocation = directory
        };
    }
}
