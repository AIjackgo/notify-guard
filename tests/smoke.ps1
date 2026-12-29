# Smoke tests for NotifyGuard CLI (run after build.ps1)
param(
    [string]$Exe = (Join-Path $PSScriptRoot '..\NotifyGuard.exe')
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Exe)) { throw "exe not found: $Exe (run build.ps1 first)" }
$exe = (Resolve-Path -LiteralPath $Exe).Path
$script:failures = 0

function Invoke-Cli {
    param([string[]]$CliArgs)
    $tmp = [System.IO.Path]::GetTempFileName()
    try {
        $p = Start-Process -FilePath $exe -ArgumentList $CliArgs -Wait -PassThru -RedirectStandardOutput $tmp
        $text = ''
        if (Test-Path -LiteralPath $tmp) { $text = [System.IO.File]::ReadAllText($tmp) }
        return @{ Code = $p.ExitCode; Text = $text }
    } finally {
        Remove-Item -LiteralPath $tmp -ErrorAction SilentlyContinue
    }
}

function Check {
    param([string]$Name, [bool]$Ok, [string]$Detail)
    if ($Ok) { Write-Host ("PASS  " + $Name) }
    else { Write-Host ("FAIL  " + $Name + "  " + $Detail); $script:failures++ }
}

# --version
$r = Invoke-Cli @('--version')
Check '--version' ($r.Code -eq 0 -and $r.Text -match 'NotifyGuard\s+\d+\.\d+\.\d+') ("code=$($r.Code) text=$($r.Text)")

# --help
$r = Invoke-Cli @('--help')
Check '--help' ($r.Code -eq 0 -and $r.Text -match '--sweep' -and $r.Text -match '--status') ("code=$($r.Code)")

# --sweep
$r = Invoke-Cli @('--sweep')
Check '--sweep exit 0' ($r.Code -eq 0 -and $r.Text -match 'sweep: found=\d+ closed=\d+ failed=\d+ ms=\d+') ("code=$($r.Code) text=$($r.Text)")
Check '--sweep no failures' ($r.Text -match 'failed=0') ("text=$($r.Text)")

# --status: exit 0 (running) or 1 (not running); output must have running= + closed_total=
$r = Invoke-Cli @('--status')
$okStatus = (($r.Code -eq 0) -or ($r.Code -eq 1)) -and ($r.Text -match 'running=(true|false)') -and ($r.Text -match 'closed_total=\d+')
Check '--status' $okStatus ("code=$($r.Code) text=$($r.Text)")

if ($script:failures -gt 0) { throw "$($script:failures) smoke check(s) failed" }
Write-Host 'all smoke checks passed'
