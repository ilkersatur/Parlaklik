# Parlaklık kurulum betiği
#  - Uygulamayı derler ve %LOCALAPPDATA%\Programs\Parlaklik klasörüne kurar
#  - Windows açılışında otomatik başlatır (HKCU\...\Run)
#  - Masaüstüne ve Başlat menüsüne kısayol ekler
# Kullanım:   powershell -ExecutionPolicy Bypass -File install.ps1
# Kaldırma:   powershell -ExecutionPolicy Bypass -File install.ps1 -Uninstall
param([switch]$Uninstall)

$ErrorActionPreference = 'Stop'
$appName    = 'Parlaklik'
$installDir = Join-Path $env:LOCALAPPDATA "Programs\$appName"
$exe        = Join-Path $installDir "$appName.exe"
$runKey     = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$approvedKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run'
$desktopLnk = Join-Path ([Environment]::GetFolderPath('Desktop')) 'Parlaklık.lnk'
$startLnk   = Join-Path ([Environment]::GetFolderPath('Programs')) 'Parlaklık.lnk'

# Çalışan kopyayı kapat (dosya kilitli kalmasın)
Get-Process $appName -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500

if ($Uninstall) {
    Remove-ItemProperty -Path $runKey -Name $appName -ErrorAction SilentlyContinue
    Remove-ItemProperty -Path $approvedKey -Name $appName -ErrorAction SilentlyContinue
    Remove-Item $desktopLnk, $startLnk -ErrorAction SilentlyContinue
    Remove-Item (Join-Path (Split-Path $desktopLnk) "$appName.lnk"), (Join-Path (Split-Path $startLnk) "$appName.lnk") -ErrorAction SilentlyContinue
    Remove-Item $installDir -Recurse -Force -ErrorAction SilentlyContinue
    Write-Host 'Parlaklık kaldırıldı.'
    return
}

# Derle
$src = $PSScriptRoot
if (-not (Test-Path (Join-Path $src 'app.ico'))) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $src 'tools\make-icon.ps1')
}
dotnet publish (Join-Path $src 'Parlaklik.csproj') -c Release -r win-x64 --self-contained false `
    -p:PublishSingleFile=true -p:DebugType=None -o $installDir
if ($LASTEXITCODE -ne 0) { throw 'Derleme başarısız.' }

# Otomatik başlatma
Set-ItemProperty -Path $runKey -Name $appName -Value "`"$exe`" --autostart"
# Görev Yöneticisi > Başlangıç uygulamaları: "Etkin" olarak işaretle
# (bazı Windows 11 kurulumları işaretsiz kayıtları açılışta başlatmıyor)
if (-not (Test-Path $approvedKey)) { New-Item -Path $approvedKey -Force | Out-Null }
New-ItemProperty -Path $approvedKey -Name $appName -PropertyType Binary -Value ([byte[]](2,0,0,0,0,0,0,0,0,0,0,0)) -Force | Out-Null

# Kısayollar
$shell = New-Object -ComObject WScript.Shell
foreach ($lnk in $desktopLnk, $startLnk) {
    # WScript.Shell Türkçe karakterli adı bozuyor: önce ASCII adla kaydedip sonra yeniden adlandır.
    $tmp = Join-Path (Split-Path $lnk) "$appName.lnk"
    $s = $shell.CreateShortcut($tmp)
    $s.TargetPath       = $exe
    $s.WorkingDirectory = $installDir
    $s.IconLocation     = "$exe,0"
    $s.Description      = 'Ekran parlaklığını ayarla'
    $s.Save()
    if (Test-Path -LiteralPath $lnk) { Remove-Item -LiteralPath $lnk -Force }
    Move-Item -LiteralPath $tmp -Destination $lnk
}

# Başlat
Start-Process $exe -ArgumentList '--autostart'
Write-Host "Kuruldu: $exe"
Write-Host 'Masaüstü ve Başlat menüsü kısayolu eklendi, Windows açılışında otomatik başlayacak.'
