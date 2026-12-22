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

    // SMTP ayarları: şifre ASLA appsettings'e yazılmaz; user-secrets veya ortam değişkeni (Email__Smtp__Password).
    public string? SmtpHost { get; set; }
    public int SmtpPort { get; set; } = 587;
    public bool SmtpUseSsl { get; set; } = true;
    public string? SmtpUser { get; set; }
    public string? SmtpPassword { get; set; }
}

/// <summary>
/// .NET'in yerleşik SmtpClient'ı ile gönderim. Pickup modunda aynı sınıf e-postayı ağa göndermek yerine
/// .eml dosyası olarak yazar: demo ortamında yanlışlıkla kimseye e-posta gitmez, dosya Outlook ile açılıp görülebilir.
/// </summary>
internal sealed class EmailSender : IEmailSender
{
    private readonly EmailOptions _options;
    private readonly string _contentRoot;
    private readonly ILogger<EmailSender> _logger;

    public EmailSender(IOptions<EmailOptions> options, IHostEnvironment env, ILogger<EmailSender> logger)
    {
        _options = options.Value;
        _contentRoot = env.ContentRootPath;
        _logger = logger;
    }

    public async Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        using var mail = new MailMessage
        {
            From = new MailAddress(_options.From, _options.FromName),
            Subject = message.Subject,
            Body = message.HtmlBody,
            IsBodyHtml = true,
            BodyEncoding = System.Text.Encoding.UTF8,
            SubjectEncoding = System.Text.Encoding.UTF8
        };

        // Alıcılar birbirini görmesin.
        foreach (var to in message.To)
        {
            mail.Bcc.Add(to);
        }

        mail.To.Add(new MailAddress(_options.From, _options.FromName));

        using var client = CreateClient();
        await client.SendMailAsync(mail, ct);
        _logger.LogInformation("E-posta gönderildi ({Mode}): {Subject}, {Count} alıcı", _options.Mode, message.Subject, message.To.Count);
    }

    private SmtpClient CreateClient()
    {
        if (string.Equals(_options.Mode, "Smtp", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(_options.SmtpHost))
            {
                throw new InvalidOperationException("Email:SmtpHost ayarlanmamış.");
            }

            return new SmtpClient(_options.SmtpHost, _options.SmtpPort)
            {
                EnableSsl = _options.SmtpUseSsl,
                Credentials = string.IsNullOrEmpty(_options.SmtpUser)
                    ? null
                    : new NetworkCredential(_options.SmtpUser, _options.SmtpPassword)
            };
        }

        var directory = Path.GetFullPath(Path.Combine(_contentRoot, _options.PickupDirectory));
        Directory.CreateDirectory(directory);
        return new SmtpClient
        {
            DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory,
            PickupDirectoryLocation = directory
        };
    }
}
