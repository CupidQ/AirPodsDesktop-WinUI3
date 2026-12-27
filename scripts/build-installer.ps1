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
    -p:WindowsAppSDKSelfContained=true -p:PublishTrimmed=false -p:DebugType=embedded -p:CopyOutputSymbolsToPublishDirectory=false -o $sdkOutput /nr:false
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
[xml]$appProject = Get-Content -LiteralPath (Join-Path $packageRoot 'app\AirPodsDesktop\AirPodsDesktop.csproj')
$appVersion = $appProject.SelectSingleNode('/Project/PropertyGroup/Version').InnerText
if ($appVersion -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid installer version.' }
& $IsccPath '/Qp' "/DAppVersion=$appVersion" "/DPublishDir=$publishDir" (Join-Path $PSScriptRoot 'installer\AirPodsDesktop.iss')
if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }
$setupFile = Join-Path $packageRoot "dist\AirPodsDesktop-WinUI3-$appVersion-Setup-x64.exe"
$setupHash = (Get-FileHash -LiteralPath $setupFile -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -LiteralPath (Join-Path $packageRoot 'dist\SHA256SUMS.txt') `
    -Value "$setupHash  $([IO.Path]::GetFileName($setupFile))" -Encoding ascii
Write-Host "Installer: $setupFile"
Write-Host "APD_PACKAGE installer_sha256=$setupHash"

if ($env:GITHUB_ACTIONS -eq 'true' -and $env:RUNNER_ENVIRONMENT -eq 'github-hosted') {
    Write-Host "APD_METRIC installer_bytes=$((Get-Item -LiteralPath $setupFile).Length)"
    try {
        # One-time comparison against the immutable round-80 source on this Windows worker.
        $before = 'b61d6e742d09c1a9475314119f306e58102bdc27'
        $beforeDir = Join-Path $testDir 'reference'
        $archiveFile = Join-Path $testDir 'reference.tar'
        New-Item -ItemType Directory -Path $beforeDir | Out-Null
        & git fetch --no-tags --depth=1 origin $before
        if ($LASTEXITCODE -ne 0) { throw 'Could not read pinned reference commit.' }
        & git archive --format=tar -o $archiveFile $before
        if ($LASTEXITCODE -ne 0) { throw 'Could not create reference checkout.' }
        & tar.exe -xf $archiveFile -C $beforeDir
        if ($LASTEXITCODE -ne 0) { throw 'Could not extract reference checkout.' }
        $reference = Join-Path $beforeDir 'dist\publish'
        Push-Location $beforeDir
        try {
            & cargo build -p apd-core --release --locked
            if ($LASTEXITCODE -ne 0) { throw 'Reference core build failed.' }
            & $dotnet publish '.\app\AirPodsDesktop\AirPodsDesktop.csproj' -c Release -r win-x64 --self-contained true -p:Platform=x64 -p:WindowsAppSDKSelfContained=true -p:PublishTrimmed=false -o $reference /nr:false
            if ($LASTEXITCODE -ne 0) { throw 'Reference build failed.' }
            Copy-Item -Path (Join-Path $VcRedistDir '*.dll') -Destination $reference -Force
        } finally {
            Pop-Location
        }
        & (Join-Path $PSScriptRoot 'check-window.ps1') -PublishDir $publishDir -ReferenceDir $reference -Repeat 17 -IdleSeconds 5
    } catch {
        Write-Warning "WinUI startup probe: $($_.Exception.Message)"
        # Preserve the startup exception, including missing XAML resource keys.
        $log = Get-ChildItem -Path "$env:LOCALAPPDATA\AirPodsDesktop\logs\apd-*.log" -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if ($log) { Get-Content -LiteralPath $log.FullName -Tail 24 }
        throw
    }
}
