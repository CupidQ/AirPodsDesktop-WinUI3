param(
    [string]$IsccPath,
    [string]$VcRedistDir,
    [switch]$FullRuntime
)

$ErrorActionPreference = 'Stop'
$packageRoot = Split-Path -Parent $PSScriptRoot
Set-Location $packageRoot

if (-not $IsccPath) {
    $compilerCommand = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($compilerCommand) { $IsccPath = $compilerCommand.Source }
    foreach ($compilerCandidate in @(
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 7\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    )) {
        if (-not $IsccPath -and (Test-Path -LiteralPath $compilerCandidate)) { $IsccPath = $compilerCandidate }
    }
}
if (-not $IsccPath -or -not (Test-Path -LiteralPath $IsccPath)) {
    throw 'Install Inno Setup 6.5+ or pass -IsccPath to ISCC.exe.'
}

if (-not $VcRedistDir) {
    if ($env:VCToolsRedistDir) {
        $VcRedistDir = Join-Path $env:VCToolsRedistDir 'x64\Microsoft.VC143.CRT'
    } else {
        $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
        if (Test-Path -LiteralPath $vswhere) {
            $vsInstall = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
            if ($vsInstall) {
                $redistBase = Join-Path $vsInstall 'VC\Redist\MSVC'
                $redistVersion = Get-ChildItem -LiteralPath $redistBase -Directory |
                    Where-Object { $_.Name -match '^\d+\.\d+\.\d+$' } |
                    Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
                if ($redistVersion) { $VcRedistDir = Join-Path $redistVersion.FullName 'x64\Microsoft.VC143.CRT' }
            }
        }
    }
}
if (-not $VcRedistDir -or -not (Test-Path -LiteralPath (Join-Path $VcRedistDir 'vcruntime140.dll'))) {
    throw 'Visual C++ x64 app-local redistributables not found. Pass -VcRedistDir to Microsoft.VC143.CRT.'
}

. (Join-Path $PSScriptRoot 'build.ps1')
$dotnet = Find-DotNet
$publishDir = Join-Path $packageRoot 'dist\publish'
$sdkOutput = if ($FullRuntime) { $publishDir } else { Join-Path $packageRoot 'dist\publish-full' }
# Keep the SDK's original payload for comparison. Never modify its DLLs.
foreach ($stage in @($publishDir, $sdkOutput) | Select-Object -Unique) {
    if (Test-Path -LiteralPath $stage) {
        $item = Get-Item -LiteralPath $stage
        if ($item.FullName -ne $stage -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Unexpected staging path: $stage"
        }
        Remove-Item -LiteralPath $stage -Recurse -Force
    }
}
if ($runPageProbe) {
    # dotnet publish will rebuild without the fixture. Retain its separate
    # assembly outside the installer to check the exact runtime we ship.
    $testDir = Join-Path $env:RUNNER_TEMP ("apd-runtime-" + [guid]::NewGuid())
    New-Item -ItemType Directory -Path $testDir | Out-Null
    $probeAssembly = Join-Path $testDir 'probe.dll'
    Copy-Item -LiteralPath (Join-Path (Split-Path -Parent $probeExe) 'AirPodsDesktop.dll') -Destination $probeAssembly
}
& $dotnet publish (Join-Path $packageRoot 'app\AirPodsDesktop\AirPodsDesktop.csproj') `
    -c Release -r win-x64 --self-contained true -p:Platform=x64 `
    -p:ApdPageProbe=false -p:WindowsAppSDKSelfContained=true -p:PublishTrimmed=false -p:DebugType=embedded -p:CopyOutputSymbolsToPublishDirectory=false -o $sdkOutput /nr:false
if ($LASTEXITCODE -ne 0) { throw 'Self-contained publish failed.' }
if (!$FullRuntime) {
    & $dotnet run --project (Join-Path $PSScriptRoot 'RuntimePack\RuntimePack.csproj') -c Release -- $sdkOutput $publishDir
    if ($LASTEXITCODE -ne 0) { throw 'Runtime dependency analysis failed.' }
}

Copy-Item -Path (Join-Path $VcRedistDir '*.dll') -Destination $publishDir -Force
Copy-Item -LiteralPath (Join-Path $packageRoot 'LICENSE') -Destination $publishDir
# Ship the offline guide. Repository screenshots and benchmark records stay online.
Copy-Item -LiteralPath (Join-Path $packageRoot 'docs\start.md') -Destination (Join-Path $publishDir 'README.md')
$guideDir = Join-Path $publishDir 'docs'
New-Item -ItemType Directory -Path $guideDir -Force | Out-Null
foreach ($guide in @('airpods-control.md', 'development.md')) {
    Copy-Item -LiteralPath (Join-Path $packageRoot "docs\$guide") -Destination $guideDir
}

$runtimeConfig = Get-Content -LiteralPath (Join-Path $publishDir 'AirPodsDesktop.runtimeconfig.json') -Raw | ConvertFrom-Json
$runtimeVersion = $runtimeConfig.runtimeOptions.includedFrameworks | Where-Object name -eq 'Microsoft.NETCore.App' | Select-Object -ExpandProperty version
if (-not $runtimeVersion -or $runtimeConfig.runtimeOptions.framework) { throw 'The .NET runtime was not bundled.' }
$packageCache = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget\packages' }
$noticeDir = Join-Path $publishDir 'ThirdPartyNotices'
New-Item -ItemType Directory -Path $noticeDir -Force | Out-Null
foreach ($noticePackage in @(
    @{ Prefix = 'dotnet'; Path = "microsoft.netcore.app.runtime.win-x64\$runtimeVersion"; Files = @('LICENSE.TXT', 'THIRD-PARTY-NOTICES.TXT') },
    @{ Prefix = 'windowsappsdk'; Path = 'microsoft.windowsappsdk\1.5.240802000'; Files = @('license.txt', 'NOTICE.txt') }
)) {
    foreach ($noticeFile in $noticePackage.Files) {
        Copy-Item -LiteralPath (Join-Path $packageCache (Join-Path $noticePackage.Path $noticeFile)) `
            -Destination (Join-Path $noticeDir ($noticePackage.Prefix + '-' + $noticeFile))
    }
}

[xml]$appProject = Get-Content -LiteralPath (Join-Path $packageRoot 'app\AirPodsDesktop\AirPodsDesktop.csproj') -Raw
& (Join-Path $PSScriptRoot 'package-notices.ps1') -Project $appProject -PackageCache $packageCache `
    -Destination (Join-Path $noticeDir 'dependencies.zip')

foreach ($requiredFile in @('AirPodsDesktop.exe', 'apd_core.dll', 'Microsoft.UI.Xaml.dll', 'coreclr.dll', 'hostfxr.dll', 'vcruntime140.dll', 'msvcp140.dll')) {
    if (-not (Test-Path -LiteralPath (Join-Path $publishDir $requiredFile))) { throw "Missing payload: $requiredFile" }
}
if ($runPageProbe -and !$FullRuntime) {
    # The probe uses a disposable copy, never the files passed to Inno Setup.
    $runtimeTest = Join-Path $testDir 'app'
    Copy-Item -LiteralPath $publishDir -Destination $runtimeTest -Recurse
    Copy-Item -LiteralPath $probeAssembly -Destination (Join-Path $runtimeTest 'AirPodsDesktop.dll') -Force
    & (Join-Path $PSScriptRoot 'test-pages.ps1') -AppPath (Join-Path $runtimeTest 'AirPodsDesktop.exe')
    Write-Host 'APD_UI runtime_package_passed'
}
$appVersion = $appProject.SelectSingleNode('/Project/PropertyGroup/Version').InnerText
if ($appVersion -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid installer version.' }
[xml]$win32Manifest = Get-Content -LiteralPath (Join-Path $packageRoot 'app\AirPodsDesktop\app.manifest') -Raw
[xml]$manifest = Get-Content -LiteralPath (Join-Path $packageRoot 'app\AirPodsDesktop\Package.appxmanifest') -Raw
$assemblyVersion = [System.Reflection.AssemblyName]::GetAssemblyName((Join-Path $publishDir 'AirPodsDesktop.dll')).Version.ToString()
if ($manifest.Package.Identity.Version -ne "$appVersion.0" -or $assemblyVersion -ne "$appVersion.0" -or
    $win32Manifest.assembly.assemblyIdentity.version -ne "$appVersion.0") {
    throw "Version mismatch. Expected $appVersion.0 in both manifests and the published assembly."
}
# Pin names and content to the last official installer. Omit every file
# present in this build, including optional DLLs restored by -FullRuntime.
$inventory = Join-Path $PSScriptRoot 'installer\obsolete-v0.1.1.sha256'
$obsolete = Join-Path $packageRoot 'dist\obsolete-v0.1.1.iss'
$calls = @(foreach ($row in Get-Content -LiteralPath $inventory) {
    if ($row -cnotmatch '^([a-f0-9]{64})  ([A-Za-z0-9_][A-Za-z0-9_.-]*\.(?:dll|pdb))$') {
        throw 'Invalid v0.1.1 inventory entry.'
    }
    $hash, $name = $Matches[1], $Matches[2]
    if (!(Test-Path -LiteralPath (Join-Path $publishDir $name))) {
        "    RetireOldFile('$name', '$hash');"
    }
})
[IO.File]::WriteAllLines($obsolete, [string[]]$calls)
& $IsccPath '/Qp' "/DAppVersion=$appVersion" "/DPublishDir=$publishDir" "/DObsoleteList=$obsolete" `
    (Join-Path $PSScriptRoot 'installer\AirPodsDesktop.iss')
if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }
$setupFile = Join-Path $packageRoot "dist\AirPodsDesktop-WinUI3-$appVersion-Setup-x64.exe"
$setupHash = (Get-FileHash -LiteralPath $setupFile -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -LiteralPath (Join-Path $packageRoot 'dist\SHA256SUMS.txt') `
    -Value "$setupHash  $([IO.Path]::GetFileName($setupFile))" -Encoding ascii
Write-Host "Installer: $setupFile"
Write-Host "APD_PACKAGE installer_sha256=$setupHash"

if ($runPageProbe) {
    Write-Host "APD_METRIC installer_bytes=$((Get-Item -LiteralPath $setupFile).Length)"
    try {
        & (Join-Path $PSScriptRoot 'check-window.ps1') -PublishDir $publishDir -Repeat 5 -IdleSeconds 5
        & (Join-Path $PSScriptRoot 'check-installer.ps1') -Setup $setupFile -PublishDir $publishDir -Version $appVersion
    } catch {
        Write-Warning "Packaged app or installer check: $($_.Exception.Message)"
        # Include startup exceptions such as missing XAML resource keys.
        $log = Get-ChildItem -Path "$env:LOCALAPPDATA\AirPodsDesktop\logs\apd-*.log" -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if ($log) { Get-Content -LiteralPath $log.FullName -Tail 24 }
        throw
    }
}
