# This must be the separate development build. Release packages exclude the page probe.
param([Parameter(Mandatory)] [string] $AppPath, [switch] $NoImages)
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
    if (!$NoImages -and $env:RUNNER_ENVIRONMENT -eq 'github-hosted') {
        foreach ($name in @("device", "night", "player", "control", "control-talk", "focus-live", "mini-small")) {
            $imagePath = Join-Path $folder ($name + ".png")
            $preview = [Convert]::ToBase64String([IO.File]::ReadAllBytes($imagePath))
            $label = if ($name -eq "device") { "APD_SAMPLE " } else { "APD_SAMPLE_$name " }
            for ($offset = 0; $offset -lt $preview.Length; $offset += 2048) {
                Write-Host ($label + $preview.Substring($offset, [Math]::Min(2048, $preview.Length - $offset)))
            }
        }
    }
} finally {
    $app.Dispose()
}
