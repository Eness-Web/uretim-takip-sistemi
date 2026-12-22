<#
.SYNOPSIS
  Geliştirme veritabanını (mes_dev) ve uygulama kullanıcısını (mes_app) kurar.

.DESCRIPTION
  1. mes_app için rastgele, güçlü bir şifre üretir (ekrana YAZILMAZ).
  2. MySQL'e root ile bağlanıp veritabanını ve kullanıcıyı oluşturur.
     Root şifresini MySQL kendisi sorar; script onu görmez ve saklamaz.
  3. Bağlantı cümlesini dotnet user-secrets'a yazar (repo dışında, kullanıcı profilinde).

  Tekrar çalıştırılabilir: kullanıcı varsa şifresi yenilenir, secret güncellenir.
#>
$ErrorActionPreference = 'Stop'

$mysql = 'C:\Program Files\MySQL\MySQL Server 8.4\bin\mysql.exe'
$root = Split-Path -Parent $PSScriptRoot
$webProject = Join-Path $root 'src\Mes.Web'

# --- 1. Rastgele şifre (32 karakter, harf+rakam; SQL ve bağlantı cümlesinde kaçış gerektirmez) ---
$chars = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789'
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$buffer = New-Object byte[] 1
$password = ''
while ($password.Length -lt 32) {
    $rng.GetBytes($buffer)
    # Rejection sampling: mod alırken bazı karakterlerin daha sık çıkmasını önler
    if ($buffer[0] -lt (256 - (256 % $chars.Length))) {
        $password += $chars[$buffer[0] % $chars.Length]
    }
}

# --- 2. SQL: geçici dosyaya yaz, çalıştır, hemen sil ---
$sql = @"
CREATE DATABASE IF NOT EXISTS mes_dev CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
CREATE USER IF NOT EXISTS 'mes_app'@'localhost' IDENTIFIED BY '$password';
ALTER USER 'mes_app'@'localhost' IDENTIFIED BY '$password';
GRANT ALL PRIVILEGES ON mes_dev.* TO 'mes_app'@'localhost';
FLUSH PRIVILEGES;
"@
$sqlFile = Join-Path $env:TEMP ("mes-setup-" + [guid]::NewGuid() + '.sql')
try {
    Set-Content -Path $sqlFile -Value $sql -Encoding ascii
    Write-Host "MySQL root şifren sorulacak:" -ForegroundColor Cyan
    & $mysql -u root -p -e "source $($sqlFile.Replace('\','/'))"
    if ($LASTEXITCODE -ne 0) { throw "MySQL komutu başarısız oldu (çıkış kodu $LASTEXITCODE)." }
}
finally {
    Remove-Item $sqlFile -Force -ErrorAction SilentlyContinue
}

# --- 3. Bağlantı cümlesini user-secrets'a yaz ---
$cs = "Server=localhost;Port=3306;Database=mes_dev;User=mes_app;Password=$password"
dotnet user-secrets set "ConnectionStrings:MesDb" $cs --project $webProject | Out-Null
if ($LASTEXITCODE -ne 0) { throw "user-secrets yazılamadı." }

Write-Host "Tamam: mes_dev veritabanı ve mes_app kullanıcısı hazır, bağlantı user-secrets'a kaydedildi." -ForegroundColor Green
