$ErrorActionPreference = 'Continue'
$base = Join-Path $env:LOCALAPPDATA 'EchoDesk'
$dest = Join-Path $base 'app'
$exe = Join-Path $dest 'EchoDesk.exe'
if ((Read-Host 'Desinstalar EchoDesk? (S/N)') -notmatch '^[sSyY]') { exit 0 }
Get-Process -Name EchoDesk -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force -ErrorAction SilentlyContinue
Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'EchoDesk' -ErrorAction SilentlyContinue
Remove-Item -LiteralPath (Join-Path ([Environment]::GetFolderPath('Desktop')) 'EchoDesk.lnk') -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath (Join-Path ([Environment]::GetFolderPath('Programs')) 'EchoDesk') -Recurse -Force -ErrorAction SilentlyContinue
if ((Read-Host 'Borrar tambien tus perfiles, PIN y configuracion? (S/N)') -match '^[sSyY]') { Remove-Item -LiteralPath (Join-Path $base 'data') -Recurse -Force -ErrorAction SilentlyContinue }
if ((Read-Host 'Eliminar la regla de firewall de EchoDesk, si existe? (S/N)') -match '^[sSyY]') {
    try { Start-Process powershell.exe -Verb RunAs -Wait -ArgumentList '-NoProfile -Command "Remove-NetFirewallRule -Name ''EchoDesk.Local.Private'' -ErrorAction SilentlyContinue"' } catch { Write-Host 'La regla de firewall no se elimino. Puedes quitarla desde Windows Defender Firewall.' }
}
# Remove the running script and its folder from a separate process after this script exits.
$cmd = 'timeout /t 2 /nobreak >nul & rmdir /s /q "' + $dest + '"'
Start-Process -FilePath 'cmd.exe' -ArgumentList ('/c ' + $cmd) -WindowStyle Hidden
Write-Host 'EchoDesk se ha desinstalado. La configuracion solo se conserva si elegiste conservarla.' -ForegroundColor Green
Start-Sleep -Seconds 1
