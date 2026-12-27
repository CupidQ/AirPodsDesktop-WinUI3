# This must be the separate development build. Release packages exclude the page probe.
param([Parameter(Mandatory)] [string] $AppPath)
$ErrorActionPreference = 'Stop'
$folder = Split-Path -Parent $AppPath
$report = Join-Path $folder 'ui-test.txt'
$app = Start-Process -FilePath $AppPath -WorkingDirectory $folder -PassThru
try {
    if (!$app.WaitForExit(75000)) {
        $app.Kill()
        throw 'WinUI page validation timed out.'
    }
    $lines = if (Test-Path -LiteralPath $report) { Get-Content -LiteralPath $report } else { @() }
    $lines | ForEach-Object { Write-Host $_ }
    if ($app.ExitCode -ne 0 -or $lines -notcontains 'APD_UI_PASSED') {
        $log = Get-ChildItem -Path "$env:LOCALAPPDATA\AirPodsDesktop\logs\apd-*.log" -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if ($log) { Get-Content -LiteralPath $log.FullName -Tail 24 }
        throw "WinUI page validation failed, exit code $($app.ExitCode)"
    }
} finally {
    $app.Dispose()
}
