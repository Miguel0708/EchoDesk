$ErrorActionPreference = 'Stop'
try {
    Write-Host "`n EchoDesk 1.5.0 | Instalacion local para Windows" -ForegroundColor Cyan
    $root = Split-Path $PSScriptRoot -Parent
    $base = Join-Path $env:LOCALAPPDATA 'EchoDesk'
    $dest = Join-Path $base 'app'
    $exe = Join-Path $dest 'EchoDesk.exe'
    $temp = Join-Path ([System.IO.Path]::GetTempPath()) ('EchoDesk-build-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $temp | Out-Null
    $built = Join-Path $temp 'EchoDesk.exe'
    Write-Host 'Compilando el ejecutable de Windows...' -ForegroundColor Cyan
    & (Join-Path $PSScriptRoot 'Compilar.ps1') -OutputPath $built
    New-Item -ItemType Directory -Force -Path $dest | Out-Null
    Get-Process -Name EchoDesk -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 500
    Copy-Item -LiteralPath $built -Destination $exe -Force
    foreach ($file in @('Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll','WebView2-LICENSE.txt')) { Copy-Item -LiteralPath (Join-Path $temp $file) -Destination $dest -Force }
    $icon = Join-Path $dest 'EchoDesk-1.5.0.ico'
    Copy-Item -LiteralPath (Join-Path $root 'assets\EchoDesk.ico') -Destination $icon -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'RedPrivada.ps1') -Destination $dest -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Desinstalar.ps1') -Destination $dest -Force
    Remove-Item -LiteralPath $temp -Recurse -Force
    $shell = New-Object -ComObject WScript.Shell
    $programs = Join-Path ([Environment]::GetFolderPath('Programs')) 'EchoDesk'
    New-Item -ItemType Directory -Force -Path $programs | Out-Null
    $desktop = [Environment]::GetFolderPath('Desktop')
    foreach ($lnk in @((Join-Path $programs 'EchoDesk.lnk'),(Join-Path $desktop 'EchoDesk.lnk'))) {
        $sc = $shell.CreateShortcut($lnk); $sc.TargetPath = $exe; $sc.WorkingDirectory = $dest; $sc.Description = 'Abrir configurador EchoDesk'; $sc.IconLocation = "$icon,0"; $sc.Save()
    }
    $ps = Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $sc = $shell.CreateShortcut((Join-Path $programs 'Permitir red privada.lnk')); $sc.TargetPath = $ps; $sc.Arguments = '-NoProfile -ExecutionPolicy Bypass -File "' + (Join-Path $dest 'RedPrivada.ps1') + '"'; $sc.Save()
    $sc = $shell.CreateShortcut((Join-Path $programs 'Desinstalar EchoDesk.lnk')); $sc.TargetPath = $ps; $sc.Arguments = '-NoProfile -ExecutionPolicy Bypass -File "' + (Join-Path $dest 'Desinstalar.ps1') + '"'; $sc.Save()
    Start-Process -FilePath $exe -ErrorAction Stop
    $startup = Read-Host 'Iniciar EchoDesk automaticamente con Windows? (S/N)'
    $runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
    if ($startup -match '^[sSyY]') { Set-ItemProperty -Path $runKey -Name 'EchoDesk' -Value ('"' + $exe + '" --silent') } else { Remove-ItemProperty -Path $runKey -Name 'EchoDesk' -ErrorAction SilentlyContinue }
    Write-Host "`nInstalacion completada. Se abrira la aplicacion de escritorio EchoDesk." -ForegroundColor Green
    Write-Host 'Si Windows pide permiso de firewall, permite solamente redes privadas.' -ForegroundColor Yellow
    Write-Host 'Para cerrar EchoDesk, usa su icono en el area de notificaciones.'
} catch {
    Write-Host "`nERROR: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
