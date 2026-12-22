# Geliştirme bilgisayarında e-posta gönderimini ayarlar. Şifre ekranda görünmez ve repoya girmez (user-secrets).
# Aç:   powershell -ExecutionPolicy Bypass -File tools/smtp-ayarla.ps1
# Kapat: sonuna -Kapat ekleyin (e-postalar yine klasöre yazılır).
param(
    [string]$Sunucu = 'smtp.gmail.com',
    [int]$Port = 587,
    [switch]$Kapat
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '..\src\Mes.Web'
$OutputEncoding = New-Object System.Text.UTF8Encoding($false)

function Save-Secret([hashtable]$values) {
    # Şifre komut satırına yazılmasın diye stdin'den verilir.
    $values | ConvertTo-Json | dotnet user-secrets set --project $project | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Ayarlar kaydedilemedi.' }
}

if ($Kapat) {
    Save-Secret @{ 'Email:Mode' = 'Pickup' }
    Write-Host 'Gerçek gönderim kapatıldı.'
    return
}

$address = (Read-Host 'Gönderen e-posta adresi').Trim()
if ($address -notmatch '^[^@\s]+@[^@\s]+\.[^@\s]+$') { throw 'Geçerli bir e-posta adresi yazın.' }

$secure = Read-Host 'Uygulama şifresi (yazarken harfler gizlenir)' -AsSecureString
$password = (New-Object System.Net.NetworkCredential('', $secure)).Password
if ($Sunucu -eq 'smtp.gmail.com') { $password = $password -replace '\s', '' } # Google şifreyi boşluklu gösterir
if (-not $password) { throw 'Şifre boş olamaz.' }

Save-Secret @{
    'Email:Mode' = 'Smtp'
    'Email:From' = $address
    'Email:SmtpHost' = $Sunucu
    'Email:SmtpPort' = "$Port"
    'Email:SmtpUser' = $address
    'Email:SmtpPassword' = $password
}
Write-Host 'Kaydedildi. Yönetim Merkezi > Rapor Alıcıları > "Deneme gönder" ile sınayın.'
