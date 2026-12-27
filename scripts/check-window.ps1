# Runs against the app-local installation on a fresh Windows runner.
# Query only this process. Don't pair, change settings, or control playback.
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $PublishDir,
    [string] $ReferenceDir,
    [ValidateRange(1, 50)] [int] $Repeat = 1,
    [ValidateRange(0, 60)] [int] $IdleSeconds = 0
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
$files = @(Get-ChildItem -LiteralPath $PublishDir -Recurse -File)
$total = ($files | Measure-Object Length -Sum).Sum
Write-Host "APD_METRIC payload_bytes=$total"
Write-Host "APD_PACKAGE file_count=$($files.Count)"
foreach ($file in ($files | Sort-Object Length -Descending | Select-Object -First 25)) {
    Write-Host "APD_SIZE bytes=$($file.Length) file=$($file.Name)"
}
foreach ($group in ($files | Group-Object Extension | Sort-Object Name)) {
    $bytes = ($group.Group | Measure-Object Length -Sum).Sum
    Write-Host "APD_GROUP extension=$($group.Name) count=$($group.Count) bytes=$bytes"
}
# With two builds, alternate AB and BA to share the same runner, radio
# state and power plan. Report the first pair separately from warm starts.
$trials = if ($ReferenceDir) { 2 * $Repeat } else { $Repeat }
for ($trial = 0; $trial -lt $trials; $trial++) {
    $i = if ($ReferenceDir) { $trial -shr 1 } else { $trial }
    $reference = $ReferenceDir -and ($i % 2 -eq $trial % 2)
    $folder = if ($reference) { $ReferenceDir } else { $PublishDir }
    $label = if ($reference) { 'reference' } else { 'current' }
    $appFile = Join-Path $folder 'AirPodsDesktop.exe'
    Write-Host "APD_TRIAL run=$i build=$label"
    $clock = [System.Diagnostics.Stopwatch]::StartNew()
    $app = Start-Process -FilePath $appFile -WorkingDirectory $folder -PassThru
    try {
        do {
            Start-Sleep -Milliseconds 20
            $app.Refresh()
            if ($app.HasExited) { throw "Window closed at startup. Exit code $($app.ExitCode)" }
            if ($clock.Elapsed.TotalSeconds -gt 25) { throw 'No visible window within 25 seconds.' }
        } until ($app.MainWindowHandle -ne 0 -and $app.Responding)
        $visibleMs = $clock.ElapsedMilliseconds
        $visibleCpu = $app.TotalProcessorTime.TotalMilliseconds
        Write-Host "APD_VISIBLE run=$i window_ms=$visibleMs cpu_ms=$visibleCpu"
        Start-Sleep -Seconds 3
        $app.Refresh()
        if ($app.HasExited) {
            $exitCode = "0x{0:X8}" -f $app.ExitCode
            $events = Get-WinEvent -FilterHashtable @{
                LogName = 'Application'
                Id = 1000, 1026
                StartTime = (Get-Date).AddSeconds(-35)
            } -ErrorAction SilentlyContinue
            foreach ($failure in $events) {
                if ($failure.Message -match 'AirPodsDesktop\.exe') {
                    Write-Host "APD_UI_FAILURE $($failure.ProviderName) $($failure.Message)"
                }
            }
            throw "Window closed after showing. Exit code $exitCode."
        }
        if (!$app.Responding) { throw 'Window became unresponsive at startup.' }
        Write-Host "APD_METRIC run=$i window_ms=$visibleMs working_set=$($app.WorkingSet64) private_bytes=$($app.PrivateMemorySize64) cpu_ms=$($app.TotalProcessorTime.TotalMilliseconds)"
        Write-Host "APD_PEAK run=$i working_set=$($app.PeakWorkingSet64) paged_bytes=$($app.PeakPagedMemorySize64)"
        if ($IdleSeconds -gt 0) {
            # Sample before UI Automation creates peers. CPU is process time.
            $settledCpu = $app.TotalProcessorTime
            $startIdle = $clock.ElapsedMilliseconds
            Start-Sleep -Seconds $IdleSeconds
            $app.Refresh()
            if ($app.HasExited -or !$app.Responding) { throw 'App did not remain responsive at idle.' }
            $elapsed = $clock.ElapsedMilliseconds - $startIdle
            $idleCpu = ($app.TotalProcessorTime - $settledCpu).TotalMilliseconds
            Write-Host "APD_IDLE run=$i elapsed_ms=$elapsed cpu_ms=$idleCpu working_set=$($app.WorkingSet64) private_bytes=$($app.PrivateMemorySize64) threads=$($app.Threads.Count) handles=$($app.HandleCount)"
        }
        if ($i -gt 0) { continue }
        $root = [System.Windows.Automation.AutomationElement]::FromHandle($app.MainWindowHandle)
        $ids = @('StartScanButton','BatteryTiles','Transport','ScanToggle','Search')
        foreach ($id in $ids) {
            $condition = [System.Windows.Automation.PropertyCondition]::new(
                [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $id)
            $element = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
            if ($element) {
                Write-Host "APD_UI $id $($element.Current.BoundingRectangle)"
            }
        }
        $condition = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::Button)
        $buttons = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition)
        Write-Host "APD_UI buttons=$($buttons.Count)"
        if ($buttons.Count -lt 1) { throw 'No accessible buttons in the main window.' }
    } finally {
        try {
            if (!$app.HasExited) {
                $startClose = $clock.ElapsedMilliseconds
                $null = $app.CloseMainWindow()
                if (!$app.WaitForExit(5000)) {
                    $app.Kill()
                    $app.WaitForExit()
                    throw 'App did not exit on close in the clean test profile.'
                }
                $closeMs = $clock.ElapsedMilliseconds - $startClose
                Write-Host "APD_EXIT run=$i close_ms=$closeMs exit_code=$($app.ExitCode)"
                if ($app.ExitCode -ne 0) { throw "Unexpected exit code $($app.ExitCode)" }
            }
        } finally {
            $app.Dispose()
        }
    }
}
