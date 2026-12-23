$ErrorActionPreference = 'Stop'
try {
    $exe = Join-Path $env:LOCALAPPDATA 'EchoDesk\app\EchoDesk.exe'
    if (!(Test-Path -LiteralPath $exe)) { throw 'Primero instala EchoDesk.' }
    Write-Host 'Esta opcion permite EchoDesk solo en redes privadas y desde la subred local.' -ForegroundColor Cyan
    Write-Host 'No modifica tu router ni abre EchoDesk a Internet.'
    if ((Read-Host 'Continuar y solicitar permisos de administrador? (S/N)') -notmatch '^[sSyY]') { exit 0 }
    $safeExe = $exe.Replace("'", "''")
    $command = @"
`$ErrorActionPreference='Stop'
try {
    Get-NetFirewallRule -Name 'EchoDesk.Local.Private' -ErrorAction SilentlyContinue | Remove-NetFirewallRule
    New-NetFirewallRule -Name 'EchoDesk.Local.Private' -DisplayName 'EchoDesk - red privada local' -Direction Inbound -Action Allow -Program '$safeExe' -Protocol TCP -LocalPort '8765-8784' -RemoteAddress LocalSubnet -Profile Private | Out-Null
    Write-Host 'Regla privada creada.' -ForegroundColor Green
    exit 0
} catch { Write-Host `$_.Exception.Message -ForegroundColor Red; Start-Sleep -Seconds 4; exit 1 }
"@
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($command))
    $p = Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile','-EncodedCommand',$encoded) -Verb RunAs -Wait -PassThru
    if ($p.ExitCode -ne 0) { throw 'No se pudo crear la regla.' }
    Write-Host 'Listo. Prueba nuevamente la direccion en Silk.' -ForegroundColor Green
} catch { Write-Host $_.Exception.Message -ForegroundColor Red }
Read-Host 'Pulsa Enter para cerrar'
