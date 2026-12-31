<#
Builds the Microsoft Store (MSIX) packages into dist\msix\. build.ps1 still builds the portable exe and SnapDeck module.

  .\build-msix.ps1                 Store packages for arm64 and x64, plus one bundle with both (upload the bundle)
  .\build-msix.ps1 -LocalTest      Test packages with their own identity, installable without a certificate

Needs the .NET 8 SDK and the Windows 10/11 SDK (makeappx.exe, makepri.exe). Packages are left unsigned:
the Store signs them after certification.
#>
param(
    [ValidateSet("arm64", "x64", "all")]
    [string]$Arch = "all",
    [switch]$LocalTest
)

$ErrorActionPreference = "Stop"

function Invoke-Tool([string]$Exe, [string[]]$Arguments) {
    $output = & $Exe @Arguments
    if ($LASTEXITCODE -ne 0) {
        $output | Write-Host
        throw "$(Split-Path $Exe -Leaf) failed with exit code $LASTEXITCODE"
    }
}

$dotnet = Join-Path $env:LOCALAPPDATA "Microsoft\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) { $dotnet = "dotnet" }

$sdkBin = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\10.*" -Directory -ErrorAction SilentlyContinue |
    Where-Object { Test-Path (Join-Path $_.FullName "x64\makeappx.exe") } |
    Sort-Object { [version]$_.Name } | Select-Object -Last 1
if (-not $sdkBin) { throw "makeappx.exe not found. Install the Windows SDK." }
$makeappx = Join-Path $sdkBin.FullName "x64\makeappx.exe"
$makepri = Join-Path $sdkBin.FullName "x64\makepri.exe"

$packaging = Join-Path $PSScriptRoot "packaging"
$csproj = Join-Path $PSScriptRoot "TimePulse.csproj"
$workDir = Join-Path $PSScriptRoot "obj\msix"
$outDir = Join-Path $PSScriptRoot "dist\msix"
New-Item -ItemType Directory -Path $workDir, $outDir -Force | Out-Null

# The Store reserves the fourth version number, so it is always 0.
$appVersion = ([xml](Get-Content $csproj -Raw)).SelectSingleNode("//Version").InnerText.Trim()
if ($appVersion -notmatch '^[1-9]\d*\.\d+\.\d+$') { throw "Unexpected <Version> '$appVersion' in TimePulse.csproj" }
$version = "$appVersion.0"

$suffix = ""
if ($LocalTest) {
    # Windows 11 installs unsigned packages only with this fixed OID in the publisher.
    $identity = [pscustomobject]@{
        IdentityName         = "TimePulse.LocalTest"
        Publisher            = "CN=TimePulse Local Test, OID.2.25.311729368913984317654407730594956997722=1"
        PublisherDisplayName = "TimePulse local test"
        DisplayName          = "TimePulse (local test)"
    }
    $suffix = "-localtest"
}
else {
    $identity = Get-Content (Join-Path $packaging "store-identity.json") -Raw | ConvertFrom-Json
    if ("$($identity.IdentityName) $($identity.Publisher) $($identity.PublisherDisplayName)" -match "PLACEHOLDER") {
        $suffix = "-PLACEHOLDER"
        Write-Warning "packaging\store-identity.json still has placeholders. These packages cannot be uploaded to the Store."
    }
}

$assets = Join-Path $workDir "Assets"
if (Test-Path $assets) { Remove-Item $assets -Recurse -Force }
& (Join-Path $packaging "make-logos.ps1") -OutDir $assets -StoreListingDir $outDir

$archs = if ($Arch -eq "all") { @("arm64", "x64") } else { @($Arch) }
$packages = @()
foreach ($a in $archs) {
    Write-Host "Publishing win-$a ..."
    $layout = Join-Path $workDir "layout-$a"
    if (Test-Path $layout) { Remove-Item $layout -Recurse -Force }

    # A plain folder instead of a single file: nothing to unpack at start, and smaller Store updates.
    Invoke-Tool $dotnet @("publish", $csproj, "-c", "Release", "-r", "win-$a", "--self-contained", "true",
        "-p:PublishSingleFile=false", "-p:DebugType=none", "-p:SatelliteResourceLanguages=en", "-o", $layout)

    $manifest = Get-Content (Join-Path $packaging "AppxManifest.template.xml") -Raw
    $values = @{
        IdentityName = $identity.IdentityName; Publisher = $identity.Publisher
        PublisherDisplayName = $identity.PublisherDisplayName; DisplayName = $identity.DisplayName
        Version = $version; Architecture = $a
    }
    foreach ($key in $values.Keys) {
        $manifest = $manifest.Replace("{{$key}}", [System.Security.SecurityElement]::Escape($values[$key]))
    }
    $manifestPath = Join-Path $layout "AppxManifest.xml"
    [System.IO.File]::WriteAllText($manifestPath, $manifest, (New-Object System.Text.UTF8Encoding $false))

    # Index only the logos, into a single resources.pri (the default config would split it per scale).
    $priRoot = Join-Path $workDir "pri-$a"
    if (Test-Path $priRoot) { Remove-Item $priRoot -Recurse -Force }
    New-Item -ItemType Directory -Path $priRoot | Out-Null
    Copy-Item $assets (Join-Path $priRoot "Assets") -Recurse
    $priConfig = Join-Path $workDir "priconfig-$a.xml"
    Invoke-Tool $makepri @("createconfig", "/cf", $priConfig, "/dq", "en-US", "/o")
    $config = [xml](Get-Content $priConfig -Raw)
    $split = $config.SelectSingleNode("/resources/packaging")
    if ($split) { [void]$split.ParentNode.RemoveChild($split) }
    $config.Save($priConfig)
    Invoke-Tool $makepri @("new", "/pr", $priRoot, "/cf", $priConfig, "/in", $identity.IdentityName,
        "/of", (Join-Path $layout "resources.pri"), "/o")
    Copy-Item $assets (Join-Path $layout "Assets") -Recurse

    $msix = Join-Path $outDir "TimePulse-$version-$a$suffix.msix"
    Invoke-Tool $makeappx @("pack", "/d", $layout, "/p", $msix, "/o")
    $packages += $msix
    Write-Host ("Built {0} ({1:N0} MB)" -f $msix, ((Get-Item $msix).Length / 1MB))
}

if ($packages.Count -gt 1 -and -not $LocalTest) {
    $bundleDir = Join-Path $workDir "bundle"
    if (Test-Path $bundleDir) { Remove-Item $bundleDir -Recurse -Force }
    New-Item -ItemType Directory -Path $bundleDir | Out-Null
    Copy-Item $packages $bundleDir
    $bundle = Join-Path $outDir "TimePulse-$version$suffix.msixbundle"
    Invoke-Tool $makeappx @("bundle", "/d", $bundleDir, "/p", $bundle, "/bv", $version, "/o")
    Write-Host "Built $bundle"
}
