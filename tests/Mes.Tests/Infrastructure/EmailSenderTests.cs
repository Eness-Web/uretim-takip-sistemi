using System.Net;
using System.Net.Mail;
using System.Net.Sockets;
using Mes.Application.Reporting;
using Mes.Infrastructure.Email;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Mes.Tests.Infrastructure;

public sealed class EmailSenderTests
{
    private static readonly EmailMessage Message = new(["alici@test.local"], "Haftalık rapor", "<p>Merhaba</p>");

    [Fact]
    public async Task Smtp_mail_goes_to_the_recipient_only()
    {
        using var server = new MiniSmtpServer(acceptLogin: true);
        await Sender(Smtp(server.Port)).SendAsync(Message);

        var lines = await server.LinesAsync();
        Assert.Equal(["RCPT TO:<alici@test.local>"], lines.Where(l => l.StartsWith("RCPT")));
        Assert.Contains(lines, l => l.StartsWith("MAIL FROM:<gonderen@test.local>"));
        Assert.Contains("To: alici@test.local", lines);
    }

    [Fact]
    public async Task Wrong_password_is_reported()
    {
        using var server = new MiniSmtpServer(acceptLogin: false);
        await Assert.ThrowsAsync<SmtpException>(() => Sender(Smtp(server.Port)).SendAsync(Message));
        Assert.DoesNotContain(await server.LinesAsync(), l => l.StartsWith("DATA"));
    }

    [Fact]
    public async Task Missing_settings_stop_the_send()
    {
        var options = Smtp(587);
        options.SmtpPassword = null;
        var sender = Sender(options);

        Assert.Contains("şifresi", sender.Status.Problem);
        await Assert.ThrowsAsync<InvalidOperationException>(() => sender.SendAsync(Message));

        Assert.NotNull(new EmailOptions { Mode = "Smtp" }.Problem());
        Assert.NotNull(new EmailOptions { Mode = "Smtp", SmtpHost = "x", From = "mes-demo@example.com" }.Problem());
        Assert.NotNull(new EmailOptions { Mode = "Smtp", SmtpHost = "x", SmtpPort = 465, From = "a@test.local" }.Problem());
        Assert.Null(new EmailOptions().Problem());
    }

    private static EmailOptions Smtp(int port) => new()
    {
        Mode = "Smtp", SmtpHost = "127.0.0.1", SmtpPort = port, SmtpUseSsl = false,
        From = "gonderen@test.local", SmtpUser = "gonderen@test.local", SmtpPassword = "deneme"
    };

    private static EmailSender Sender(EmailOptions options) => new(new Monitor(options), new Env(), NullLogger<EmailSender>.Instance);

    private sealed class Monitor(EmailOptions value) : IOptionsMonitor<EmailOptions>
    {
        public EmailOptions CurrentValue => value;
        public EmailOptions Get(string? name) => value;
        public IDisposable? OnChange(Action<EmailOptions, string?> listener) => null;
    }

    private sealed class Env : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";
        public string ApplicationName { get; set; } = "Test";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    /// <summary>Tek bağlantı kabul eden, bu bilgisayarda çalışan sahte SMTP sunucusu.</summary>
    private sealed class MiniSmtpServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly List<string> _lines = [];
        private readonly Task _run;

        public MiniSmtpServer(bool acceptLogin)
        {
            _listener.Start();
            _run = RunAsync(acceptLogin);
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public async Task<List<string>> LinesAsync()
        {
            await _run.WaitAsync(TimeSpan.FromSeconds(10));
            return _lines;
        }

        public void Dispose() => _listener.Stop();

        private async Task RunAsync(bool acceptLogin)
        {
            using var client = await _listener.AcceptTcpClientAsync();
            using var reader = new StreamReader(client.GetStream());
            await using var writer = new StreamWriter(client.GetStream()) { NewLine = "\r\n", AutoFlush = true };
            await writer.WriteLineAsync("220 test");
            var inData = false;
            try
            {
                while (await reader.ReadLineAsync() is { } line)
                {
                    _lines.Add(line);
                    if (inData)
                    {
                        if (line != ".") continue;
                        inData = false;
                        await writer.WriteLineAsync("250 ok");
                    }
                    else if (line.StartsWith("EHLO")) await writer.WriteLineAsync("250-test\r\n250 AUTH LOGIN");
                    else if (line.StartsWith("AUTH")) await writer.WriteLineAsync("334 UGFzc3dvcmQ6");
                    else if (line.StartsWith("DATA")) { inData = true; await writer.WriteLineAsync("354 go"); }
                    else if (line.StartsWith("MAIL") || line.StartsWith("RCPT")) await writer.WriteLineAsync(acceptLogin ? "250 ok" : "530 5.7.0 Authentication Required");
                    else if (line.StartsWith("QUIT")) { await writer.WriteLineAsync("221 bye"); return; }
                    else await writer.WriteLineAsync(acceptLogin ? "235 ok" : "535 5.7.8 bad credentials");
                }
            }
            catch (IOException)
            {
                // İstemci bağlantıyı kesti.
            }
        }
    }
}
