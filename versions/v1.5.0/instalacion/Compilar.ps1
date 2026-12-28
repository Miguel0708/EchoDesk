param(
    [Parameter(Mandatory=$true)][string]$OutputPath,
    [switch]$Tests
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$candidates = @("$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe", "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe")
$compiler = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (!$compiler) { throw 'Se necesita .NET Framework 4.8 incluido en Windows.' }
$framework = Split-Path $compiler -Parent
$metadata = Join-Path $env:WINDIR 'System32\WinMetadata'
$winmds = @('Windows.Foundation.winmd','Windows.Media.winmd','Windows.Storage.winmd','Windows.Devices.winmd','Windows.Gaming.winmd','Windows.System.winmd')
$references = @('/reference:System.dll','/reference:System.Core.dll','/reference:System.Drawing.dll','/reference:System.Windows.Forms.dll','/reference:System.Web.Extensions.dll','/reference:System.Security.dll','/reference:System.Management.dll')
foreach ($name in $winmds) {
    $file = Join-Path $metadata $name
    if (!(Test-Path -LiteralPath $file)) { throw "Faltan los metadatos de Windows necesarios: $name. Se requiere Windows 10/11 actualizado." }
    $references += "/reference:$file"
}
# Runtime facades are installed in the GAC on normal Windows machines, not necessarily in Framework\Facades.
foreach ($name in @('System.Runtime','System.Runtime.InteropServices.WindowsRuntime')) {
    $assembly = [Reflection.Assembly]::Load("$name, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a")
    if (!$assembly -or !(Test-Path -LiteralPath $assembly.Location)) { throw "Falta la biblioteca de Windows: $name." }
    $references += "/reference:$($assembly.Location)"
}
# Windows desktop accessibility provides targeted controls when Spotify has
# no registered media session. These are .NET Framework WPF assemblies.
foreach ($name in @('UIAutomationClient','UIAutomationTypes','WindowsBase')) {
    $assembly = [Reflection.Assembly]::Load("$name, Version=4.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35")
    if (!$assembly -or !(Test-Path -LiteralPath $assembly.Location)) { throw "Falta la biblioteca de accesibilidad: $name." }
    $references += "/reference:$($assembly.Location)"
}
$source = Join-Path $root 'src\EchoDesk.cs'
$displaySource = Join-Path $root 'src\DisplayShare.cs'
$virtualSource = Join-Path $root 'src\VirtualMonitor.cs'
$dashboard = Join-Path $root 'src\dashboard.html'
$brand = Join-Path $root 'assets\brand.png'
$icon = Join-Path $root 'assets\EchoDesk.ico'
if (!(Test-Path -LiteralPath $source) -or !(Test-Path -LiteralPath $displaySource) -or !(Test-Path -LiteralPath $dashboard) -or !(Test-Path -LiteralPath $brand) -or !(Test-Path -LiteralPath $icon)) { throw 'Extrae todo el archivo ZIP antes de instalar.' }
$sdk = Join-Path $root 'dependencias\WebView2'
$arch = if ([Environment]::Is64BitOperatingSystem) { 'x64' } else { 'x86' }
foreach ($line in (Get-Content (Join-Path $sdk 'ORIGEN.txt') | Select-Object -Skip 3)) {
    if ($line -match '^([0-9a-f]{64})  (.+)$') {
        $file = Join-Path $sdk ($Matches[2] -replace '/', '\')
        $expected = $Matches[1]
        if (!(Test-Path -LiteralPath $file) -or (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $expected) { throw "Dependencia WebView2 alterada: $file" }
    }
}
$dlls = @('Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll')
foreach ($dll in $dlls) { $references += "/reference:$(Join-Path $sdk $dll)" }
$target = if ($Tests) { '/target:exe' } else { '/target:winexe' }
$compileArgs = @('/nologo',$target,"/platform:$arch",'/optimize+','/codepage:65001',"/out:$OutputPath","/resource:$dashboard,dashboard.html","/resource:$brand,brand.png","/win32icon:$icon") + $references + @($source,$displaySource,$virtualSource,(Join-Path $root 'src\BatteryHub.cs'),(Join-Path $root 'src\DesktopWindow.cs'))
if ($Tests) { $compileArgs += @('/main:EchoDesk.RegressionTests',(Join-Path $root 'tests\RegressionTests.cs')) }
& $compiler @compileArgs
if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $OutputPath)) { throw 'La compilacion no termino correctamente.' }

$destination = Split-Path ([IO.Path]::GetFullPath($OutputPath)) -Parent
foreach ($dll in $dlls) { Copy-Item -LiteralPath (Join-Path $sdk $dll) -Destination $destination -Force }
Copy-Item -LiteralPath (Join-Path $sdk "$arch\WebView2Loader.dll") -Destination $destination -Force
Copy-Item -LiteralPath (Join-Path $sdk 'LICENSE.txt') -Destination (Join-Path $destination 'WebView2-LICENSE.txt') -Force
