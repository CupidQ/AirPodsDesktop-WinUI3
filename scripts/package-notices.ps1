# Bundle the original notices for the native core and Serilog without copying
# registries, source trees or machine-specific paths into the installation.
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [xml] $Project,
    [Parameter(Mandatory)] [string] $PackageCache,
    [Parameter(Mandatory)] [string] $Destination
)
$ErrorActionPreference = 'Stop'
$metadata = & cargo metadata --locked --offline --format-version 1 --filter-platform x86_64-pc-windows-msvc
if ($LASTEXITCODE -ne 0) { throw 'Cannot identify locked Rust dependencies.' }
$crates = @((ConvertFrom-Json -InputObject $metadata).packages | Where-Object source)
$rustDocs = Join-Path (& rustc --print sysroot) 'share\doc\rust'

Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::Open($Destination, [IO.Compression.ZipArchiveMode]::Create)
try {
    function Add-NoticeFile([string] $Source, [string] $Name) {
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $Source, $Name)
    }

    $report = Join-Path $rustDocs 'COPYRIGHT-library.html'
    if (!(Test-Path -LiteralPath $report)) { $report = Join-Path $rustDocs 'COPYRIGHT.html' }
    Add-NoticeFile $report ('rust/' + [IO.Path]::GetFileName($report))
    foreach ($crate in $crates) {
        $dir = Split-Path -Parent $crate.manifest_path
        $licenses = @(Get-ChildItem -LiteralPath $dir -File | Where-Object {
            $_.Name -match '^(LICENSE|UNLICENSE|COPYING|COPYRIGHT|NOTICE)([._-]|$)'
        })
        if (!$licenses.Count) { throw "Missing notice for $($crate.name)." }
        # Use the MIT alternative when explicitly offered. Retain additional
        # obligations, including the Unicode license in unicode-ident.
        if ($crate.license -in @('MIT OR Apache-2.0', '(MIT OR Apache-2.0) AND Unicode-3.0') -and
            $licenses.Name -contains 'LICENSE-MIT') {
            $licenses = $licenses | Where-Object Name -NotLike 'LICENSE-APACHE*'
        }
        foreach ($file in $licenses) {
            Add-NoticeFile $file.FullName "crates/$($crate.name)-$($crate.version)/$($file.Name)"
        }
    }

    # Serilog packages declare the SPDX license in their original NuGet
    # manifests and rely on the consumer to supply the Apache license text.
    Add-NoticeFile (Join-Path $rustDocs 'licenses\Apache-2.0.txt') 'Serilog/Apache-2.0.txt'
    foreach ($ref in $Project.SelectNodes('//PackageReference[starts-with(@Include, "Serilog")]')) {
        $id = $ref.Include.ToLowerInvariant()
        $file = Join-Path $PackageCache "$id\$($ref.Version)\$id.nuspec"
        [xml]$package = Get-Content -LiteralPath $file -Raw
        if ($package.package.metadata.license.InnerText -ne 'Apache-2.0') { throw "Check license for $id." }
        Add-NoticeFile $file "Serilog/$id.$($ref.Version).nuspec"
    }
    Write-Host "APD_PACKAGE rust_dependency_notices=$($crates.Count)"
} finally {
    $archive.Dispose()
}
