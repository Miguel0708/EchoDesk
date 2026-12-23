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
$winmds = @('Windows.Foundation.winmd','Windows.Media.winmd')
$references = @('/reference:System.dll','/reference:System.Core.dll','/reference:System.Drawing.dll','/reference:System.Windows.Forms.dll','/reference:System.Web.Extensions.dll')
foreach ($name in $winmds) {
    $file = Join-Path $metadata $name
    if (!(Test-Path -LiteralPath $file)) { throw "Faltan los metadatos de Windows necesarios: $name. Se requiere Windows 10/11 actualizado." }
    $references += "/reference:$file"
}
foreach ($name in @('System.Runtime.WindowsRuntime.dll','Facades\System.Runtime.dll')) {
    $file = Join-Path $framework $name
    if (!(Test-Path -LiteralPath $file)) { throw "Falta la biblioteca de .NET Framework necesaria: $name." }
    $references += "/reference:$file"
}
$source = Join-Path $root 'src\EchoDesk.cs'
$dashboard = Join-Path $root 'src\dashboard.html'
if (!(Test-Path -LiteralPath $source) -or !(Test-Path -LiteralPath $dashboard)) { throw 'Extrae todo el archivo ZIP antes de instalar.' }
$target = if ($Tests) { '/target:exe' } else { '/target:winexe' }
$compileArgs = @('/nologo',$target,'/platform:anycpu','/optimize+','/codepage:65001',"/out:$OutputPath","/resource:$dashboard,dashboard.html") + $references + @($source)
if ($Tests) { $compileArgs += @('/main:EchoDesk.RegressionTests',(Join-Path $root 'tests\RegressionTests.cs')) }
& $compiler @compileArgs
if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $OutputPath)) { throw 'La compilacion no termino correctamente.' }
