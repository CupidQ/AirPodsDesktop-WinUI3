# Installer integration tests run exclusively on GitHub's disposable Windows VMs.
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Setup,
    [Parameter(Mandatory)] [string] $PublishDir,
    [Parameter(Mandatory)] [string] $Version
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows -or $env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'This check requires an isolated GitHub-hosted Windows runner.'
}

$registration = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{D7E9D1F6-E584-4A25-A52B-7D7B5ECA3F88}_is1'
if (Test-Path -LiteralPath $registration) { throw 'Found an existing installation on the runner.' }
$root = Join-Path $env:RUNNER_TEMP ("AirPods Setup " + [guid]::NewGuid())
$target = Join-Path $root '桌面应用'
$profileDir = Join-Path $root 'Roaming\AirPodsDesktop'
New-Item -ItemType Directory -Path $profileDir | Out-Null
$settings = Join-Path $profileDir 'settings.json'
$previousAppData = $env:APPDATA
$files = @(Get-ChildItem -LiteralPath $PublishDir -Recurse -File)

function Invoke-Setup([string]$File, [string]$Expected) {
    $options = '/SP- /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /NOICONS /DIR="{0}"' -f $target
    $result = Start-Process -FilePath $File -ArgumentList $options -Wait -PassThru
    if ($result.ExitCode -ne 0) { throw "Installer $Expected returned $($result.ExitCode)." }
    $entry = Get-ItemProperty -LiteralPath $registration
    if ($entry.DisplayVersion -ne $Expected -or $entry.InstallLocation.TrimEnd('\') -ne $target) {
        throw "Unexpected installed version or directory for $Expected."
    }
    $assembly = Join-Path $target 'AirPodsDesktop.dll'
    if ([System.Reflection.AssemblyName]::GetAssemblyName($assembly).Version.ToString(3) -ne $Expected) {
        throw "Installed assembly has the wrong version for $Expected."
    }
}

function Test-Deployment([string]$Scenario) {
    foreach ($source in $files) {
        $relative = [System.IO.Path]::GetRelativePath($PublishDir, $source.FullName)
        $installed = Join-Path $target $relative
        if ((Get-FileHash -LiteralPath $source.FullName).Hash -ne (Get-FileHash -LiteralPath $installed).Hash) {
            throw "Installed file differs from published file: $relative"
        }
    }
    $extras = @(Get-ChildItem -LiteralPath $target -File | Where-Object {
        $_.Name -notlike 'unins*' -and !(Test-Path -LiteralPath (Join-Path $PublishDir $_.Name))
    })
    if (($Scenario -eq 'clean' -and $extras.Count) -or
        ($Scenario -eq 'upgrade' -and ($extras.Count -ne 1 -or $extras[0].Name -ne 'personal-note.txt'))) {
        throw "Unexpected files after $Scenario installation: $($extras.Name -join ', ')"
    }
    & (Join-Path $PSScriptRoot 'check-window.ps1') -PublishDir $target -Repeat 1 -IdleSeconds 1
    $extraBytes = ($extras | Measure-Object Length -Sum).Sum
    Write-Host "APD_INSTALL $Scenario version=$Version matched_files=$($files.Count) extra_files=$($extras.Count) extra_bytes=$([long]$extraBytes)"
}

function Invoke-TestUninstall {
    $uninstaller = Join-Path $target 'unins000.exe'
    $result = Start-Process -FilePath $uninstaller -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -Wait -PassThru
    if ($result.ExitCode -ne 0 -or (Test-Path -LiteralPath $registration) -or
        (Test-Path -LiteralPath (Join-Path $target 'AirPodsDesktop.exe'))) {
        throw "Uninstall failed with exit code $($result.ExitCode)."
    }
    Write-Host 'APD_INSTALL uninstalled'
}

try {
    # The Rust core resolves its settings from APPDATA. Keep the migration
    # fixture separate from all other package and UI checks in this job.
    $env:APPDATA = Split-Path -Parent $profileDir
    Invoke-Setup $Setup $Version
    Test-Deployment 'clean'
    Invoke-TestUninstall

    # Exercise a real upgrade from the last public WinUI build. Verify the
    # published checksum before running this immutable test fixture.
    $legacy = Join-Path $root 'previous.exe'
    $url = 'https://github.com/CupidQ/AirPodsDesktop-WinUI3/releases/download/v0.1.1/AirPodsDesktop-WinUI3-0.1.1-Setup-x64.exe'
    Invoke-WebRequest -Uri $url -OutFile $legacy -MaximumRetryCount 2 -TimeoutSec 90
    if ((Get-FileHash -LiteralPath $legacy).Hash -ne 'd931b6284e657cc1f78e1a351b465d4d1d68a2357ff79b41097b1b9058be8a32') {
        throw 'Unexpected checksum for the previous public installer.'
    }
    Invoke-Setup $legacy '0.1.1'
    $inventory = Join-Path $PSScriptRoot 'installer\obsolete-v0.1.1.sha256'
    $oldFiles = @(foreach ($row in Get-Content -LiteralPath $inventory) {
        $digest, $name = $row -split '  ', 2
        $file = Join-Path $target $name
        if ((Get-FileHash -LiteralPath $file).Hash -ne $digest) { throw "Invalid upgrade fixture: $name" }
        if (!(Test-Path -LiteralPath (Join-Path $PublishDir $name))) { Get-Item -LiteralPath $file }
    })
    $oldBytes = ($oldFiles | Measure-Object Length -Sum).Sum
    $fixture = Join-Path $PSScriptRoot '..\crates\apd-core\tests\fixtures\settings-v0.1.1.json'
    Copy-Item -LiteralPath $fixture -Destination $settings -Force
    $saved = (Get-FileHash -LiteralPath $settings).Hash
    $marker = Join-Path $target 'personal-note.txt'
    [IO.File]::WriteAllText($marker, 'preserve')
    Invoke-Setup $Setup $Version
    Test-Deployment 'upgrade'
    Write-Host "APD_INSTALL retired_files=$($oldFiles.Count) retired_bytes=$oldBytes"
    Invoke-TestUninstall
    if ((Get-FileHash -LiteralPath $settings).Hash -ne $saved -or [IO.File]::ReadAllText($marker) -ne 'preserve') {
        throw 'Upgrade or uninstall changed a user-owned file.'
    }
    Write-Host 'APD_INSTALL settings_and_user_files_preserved'

    # The original name alone must never authorize an upgrade cleanup.
    Invoke-Setup $legacy '0.1.1'
    $custom = Join-Path $target 'AirPodsDesktop.pdb'
    [IO.File]::WriteAllText($custom, 'modified after install')
    Invoke-Setup $Setup $Version
    if ([IO.File]::ReadAllText($custom) -ne 'modified after install') {
        throw 'Upgrade removed a modified file.'
    }
    Write-Host 'APD_INSTALL modified_file_preserved'
    Invoke-TestUninstall
} finally {
    $env:APPDATA = $previousAppData
}
