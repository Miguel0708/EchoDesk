$ErrorActionPreference = 'Stop'
try {
    Write-Host "`n EchoDesk 1.1.1 | Instalacion local para Windows" -ForegroundColor Cyan
    $root = Split-Path $PSScriptRoot -Parent
    $base = Join-Path $env:LOCALAPPDATA 'EchoDesk'
    $dest = Join-Path $base 'app'
    $exe = Join-Path $dest 'EchoDesk.exe'
    $candidates = @("$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe", "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe")
    $compiler = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (-not $compiler) { throw 'No se encontro el compilador de .NET Framework 4.x integrado en Windows. Activa o instala .NET Framework 4.8 desde Microsoft y vuelve a intentar.' }
    $source = Join-Path $root 'src\EchoDesk.cs'
    $dashboard = Join-Path $root 'src\dashboard.html'
    if (!(Test-Path -LiteralPath $source) -or !(Test-Path -LiteralPath $dashboard)) { throw 'Extrae todo el archivo ZIP antes de instalar. Faltan los archivos de la aplicacion.' }
    $temp = Join-Path ([System.IO.Path]::GetTempPath()) ('EchoDesk-build-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $temp | Out-Null
    $built = Join-Path $temp 'EchoDesk.exe'
    Write-Host 'Compilando el ejecutable de Windows...' -ForegroundColor Cyan
    $compileArgs = @('/nologo','/target:winexe','/platform:anycpu','/optimize+','/codepage:65001',"/out:$built",'/reference:System.dll','/reference:System.Core.dll','/reference:System.Drawing.dll','/reference:System.Windows.Forms.dll','/reference:System.Web.Extensions.dll',"/resource:$dashboard,dashboard.html",$source)
    & $compiler @compileArgs
    if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $built)) { throw 'La compilacion no termino correctamente. Copia el mensaje de error para solicitar ayuda.' }
    New-Item -ItemType Directory -Force -Path $dest | Out-Null
    Get-Process -Name EchoDesk -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 500
    Copy-Item -LiteralPath $built -Destination $exe -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'RedPrivada.ps1') -Destination $dest -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Desinstalar.ps1') -Destination $dest -Force
    Remove-Item -LiteralPath $temp -Recurse -Force
    $shell = New-Object -ComObject WScript.Shell
    $programs = Join-Path ([Environment]::GetFolderPath('Programs')) 'EchoDesk'
    New-Item -ItemType Directory -Force -Path $programs | Out-Null
    $desktop = [Environment]::GetFolderPath('Desktop')
    foreach ($lnk in @((Join-Path $programs 'EchoDesk.lnk'),(Join-Path $desktop 'EchoDesk.lnk'))) {
        $sc = $shell.CreateShortcut($lnk); $sc.TargetPath = $exe; $sc.WorkingDirectory = $dest; $sc.Description = 'Abrir configurador EchoDesk'; $sc.Save()
    }
    $ps = Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $sc = $shell.CreateShortcut((Join-Path $programs 'Permitir red privada.lnk')); $sc.TargetPath = $ps; $sc.Arguments = '-NoProfile -ExecutionPolicy Bypass -File "' + (Join-Path $dest 'RedPrivada.ps1') + '"'; $sc.Save()
    $sc = $shell.CreateShortcut((Join-Path $programs 'Desinstalar EchoDesk.lnk')); $sc.TargetPath = $ps; $sc.Arguments = '-NoProfile -ExecutionPolicy Bypass -File "' + (Join-Path $dest 'Desinstalar.ps1') + '"'; $sc.Save()
    $startup = Read-Host 'Iniciar EchoDesk automaticamente con Windows? (S/N)'
    $runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
    if ($startup -match '^[sSyY]') { Set-ItemProperty -Path $runKey -Name 'EchoDesk' -Value ('"' + $exe + '" --silent') } else { Remove-ItemProperty -Path $runKey -Name 'EchoDesk' -ErrorAction SilentlyContinue }
    Write-Host "`nInstalacion completada. Se abrira el configurador en tu navegador." -ForegroundColor Green
    Write-Host 'Si Windows pide permiso de firewall, permite solamente redes privadas.' -ForegroundColor Yellow
    Start-Process -FilePath $exe
    Write-Host 'Para cerrar EchoDesk, usa su icono en el area de notificaciones.'
} catch {
    Write-Host "`nERROR: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
