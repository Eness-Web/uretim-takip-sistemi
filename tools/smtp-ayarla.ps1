# Geliştirme bilgisayarında e-posta gönderimini ayarlar. Şifre ekranda görünmez ve repoya girmez (user-secrets).
# Aç:   powershell -ExecutionPolicy Bypass -File tools/smtp-ayarla.ps1
# Varsayılan sağlayıcı Resend. Başkası için: -Sunucu smtp.gmail.com
# Kapat: sonuna -Kapat ekleyin (e-postalar yine klasöre yazılır).
param(
    [string]$Sunucu = 'smtp.resend.com',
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

$resend = $Sunucu -eq 'smtp.resend.com'
$question = if ($resend) { 'Gönderen adres (alan adınız yoksa boş bırakın: onboarding@resend.dev)' } else { 'Gönderen e-posta adresi' }
$address = "$(Read-Host $question)".Trim()
if ($resend -and -not $address) { $address = 'onboarding@resend.dev' }
if ($address -notmatch '^[^@\s]+@[^@\s]+\.[^@\s]+$') { throw 'Geçerli bir e-posta adresi yazın.' }

$label = if ($resend) { 'Resend API anahtarı' } else { 'Uygulama şifresi' }
$secure = Read-Host "$label (yazarken gizlenir)" -AsSecureString
$password = (New-Object System.Net.NetworkCredential('', $secure)).Password
$password = $password -replace '\s', '' # kopyalarken gelen boşluklar; Google şifreyi zaten boşluklu gösterir
if (-not $password) { throw 'Şifre boş olamaz.' }
if ($resend -and $password -notlike 're_*') { throw 'Resend API anahtarı re_ ile başlar.' }

Save-Secret @{
    'Email:Mode' = 'Smtp'
    'Email:From' = $address
    'Email:SmtpHost' = $Sunucu
    'Email:SmtpPort' = "$Port"
    'Email:SmtpUser' = $(if ($resend) { 'resend' } else { $address })
    'Email:SmtpPassword' = $password
}
Write-Host 'Kaydedildi. Yönetim Merkezi > Rapor Alıcıları > "Deneme gönder" ile sınayın.'
