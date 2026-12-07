[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $IdentityName,
    [Parameter(Mandatory)] [string] $Publisher,
    [Parameter(Mandatory)] [string] $PublisherDisplayName,
    [Parameter(Mandatory)] [version] $Version,
    [ValidateSet('x64', 'arm64')] [string] $Architecture = 'x64',
    [string] $MakeAppxPath = 'makeappx.exe',
    [string] $ZigPath,
    [string] $OutputDirectory = (Join-Path $PSScriptRoot '../artifacts/msix')
)

$ErrorActionPreference = 'Stop'
if ($Version.Revision -lt 0) { throw 'Use a four-part package version, such as 1.0.0.0.' }
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$makeAppx = (Get-Command $MakeAppxPath -CommandType Application).Source
$output = (New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName
$stage = (New-Item -ItemType Directory -Path (Join-Path $output ([guid]::NewGuid().ToString('N')))).FullName
$payload = (New-Item -ItemType Directory -Path (Join-Path $stage 'payload')).FullName
$project = Join-Path $root 'src/DocuFlow.App/DocuFlow.App.csproj'
$source = Join-Path $root 'src/DocuFlow.Explorer/ExplorerExtension.cpp'
$exports = Join-Path $root 'src/DocuFlow.Explorer/ExplorerExtension.def'
$extension = Join-Path $stage 'DocuFlow.Explorer.dll'

# Publish alongside the native DLL so the package works without a shared .NET installation.
dotnet publish $project -c Release -r "win-$Architecture" --self-contained -o $payload -m:1 -p:UseSharedCompilation=false -p:DebugType=None
if ($LASTEXITCODE -ne 0) { throw "DocuFlow publish failed ($LASTEXITCODE)." }
if ($ZigPath) {
    $target = if ($Architecture -eq 'arm64') { 'aarch64-windows-gnu' } else { 'x86_64-windows-gnu' }
    & $ZigPath c++ -std=c++20 -O2 -target $target -static -shared $source $exports -o $extension -lole32 -lshell32 -lshlwapi -luuid
} else {
    $compiler = (Get-Command 'cl.exe' -CommandType Application).Source
    if ($env:VSCMD_ARG_TGT_ARCH -ne $Architecture) {
        throw "Use a Visual Studio Developer Command Prompt targeting $Architecture, or supply -ZigPath."
    }
    Push-Location -LiteralPath $stage
    try {
        & $compiler /nologo /std:c++20 /O2 /EHsc /LD /MT $source "/Fe:$extension" /link "/DEF:$exports" ole32.lib shell32.lib shlwapi.lib uuid.lib
    } finally { Pop-Location }
}
if ($LASTEXITCODE -ne 0) { throw "Explorer extension build failed ($LASTEXITCODE)." }
Copy-Item -LiteralPath $extension -Destination $payload

$assetFolder = (New-Item -ItemType Directory -Path (Join-Path $payload 'Assets')).FullName
Add-Type -AssemblyName System.Drawing
$logo = [Drawing.Image]::FromFile((Join-Path $root 'src/DocuFlow.UI/Assets/docuflow-logo-512.png'))
try {
    foreach ($asset in @{ 'StoreLogo' = 50; 'Square150x150Logo' = 150; 'Square44x44Logo' = 44 }.GetEnumerator()) {
        $bitmap = [Drawing.Bitmap]::new($asset.Value, $asset.Value)
        try {
            $graphics = [Drawing.Graphics]::FromImage($bitmap)
            try {
                $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $graphics.DrawImage($logo, 0, 0, $asset.Value, $asset.Value)
            } finally { $graphics.Dispose() }
            $bitmap.Save((Join-Path $assetFolder ($asset.Key + '.png')), [Drawing.Imaging.ImageFormat]::Png)
        } finally { $bitmap.Dispose() }
    }
} finally { $logo.Dispose() }

Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination (Join-Path $payload 'LICENSE.txt')
Copy-Item -LiteralPath (Join-Path $root 'THIRD-PARTY-NOTICES.md') -Destination $payload
[xml] $manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'msix/AppxManifest.xml') -Raw
$manifest.Package.Identity.Name = $IdentityName
$manifest.Package.Identity.Publisher = $Publisher
$manifest.Package.Identity.Version = $Version.ToString()
$manifest.Package.Identity.ProcessorArchitecture = $Architecture
$manifest.Package.Properties.PublisherDisplayName = $PublisherDisplayName
$manifest.Save((Join-Path $payload 'AppxManifest.xml'))

$package = Join-Path $output "DocuFlow-$Architecture-$Version.msix"
& $makeAppx pack /d $payload /p $package /o
if ($LASTEXITCODE -ne 0) { throw "MakeAppx failed ($LASTEXITCODE). The package files are in $payload." }
Write-Output $package
