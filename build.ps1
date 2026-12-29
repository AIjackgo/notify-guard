<#
.SYNOPSIS
    Build NotifyGuard.exe using the .NET Framework 4.x C# compiler (csc.exe).
    No Visual Studio / dotnet SDK required - every Windows 10/11 machine has csc.

.EXAMPLE
    ./build.ps1
    ./build.ps1 -Output .\dist\NotifyGuard.exe

.NOTES
    Requires: Windows PowerShell 5.1+ or PowerShell 7+, .NET Framework 4.8.
#>
param(
    [switch]$Clean,
    [string]$Output = ''
)
$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
if (-not $root) { $root = Split-Path -Parent $MyInvocation.MyCommand.Path }

$csc = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) {
    $csc32 = Join-Path $env:SystemRoot 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
    if (Test-Path $csc32) { $csc = $csc32 }
    else { throw "csc.exe (.NET Framework 4.x) not found under $env:SystemRoot\Microsoft.NET" }
}

if (-not $Output) { $Output = Join-Path $root 'NotifyGuard.exe' }
$outDir = Split-Path -Parent $Output
if ($outDir -and -not (Test-Path $outDir)) { New-Item -ItemType Directory -Path $outDir | Out-Null }

$srcDir   = Join-Path $root 'src\NotifyGuard'
$ico      = Join-Path $root 'assets\NotifyGuard.ico'
$manifest = Join-Path $srcDir 'app.manifest'
$sources  = @(Get-ChildItem -LiteralPath $srcDir -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })

if ($sources.Count -eq 0) { throw "No *.cs sources found under $srcDir" }
if (-not (Test-Path $ico)) { throw "Icon not found: $ico" }
if (-not (Test-Path $manifest)) { throw "Manifest not found: $manifest" }

if ($Clean -and (Test-Path $Output)) { Remove-Item -LiteralPath $Output -Force }

$cscArgs = @(
    '/nologo'
    '/target:winexe'
    '/optimize+'
    '/platform:anycpu'
    '/codepage:65001'
    "/out:$Output"
    "/win32icon:$ico"
    "/win32manifest:$manifest"
    '/r:System.Windows.Forms.dll'
    '/r:System.Drawing.dll'
) + $sources

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "csc.exe failed with exit code $LASTEXITCODE" }

$vi   = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($Output)
$len  = (Get-Item -LiteralPath $Output).Length
$hash = (Get-FileHash -LiteralPath $Output -Algorithm SHA256).Hash.ToLower()
Write-Host ("built {0}  version={1}  size={2}  sha256={3}" -f $Output, $vi.FileVersion, $len, $hash)
