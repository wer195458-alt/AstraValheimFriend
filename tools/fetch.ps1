# Windows twin of tools/fetch.sh: fetch what this integration builds against and bundles, from the
# Astra foundation's GitHub release, each file checked against the SHA-256 pinned in fetch.sh.
#   nuget-local/   the Astra SDK package (Astra.Unity.Sdk is not on nuget.org; nuget.config names it)
#   foundation/    the foundation's "Astra for any Unity game" zip, unpacked
# Usage: powershell -ExecutionPolicy Bypass -File tools/fetch.ps1
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')

$proj = Get-ChildItem -Filter *.csproj | Select-Object -First 1
$version = ([regex]'<AstraVersion>(.*)</AstraVersion>').Match((Get-Content $proj.FullName -Raw)).Groups[1].Value
if (-not $version) { throw "no <AstraVersion> in $($proj.Name)" }

# release   the SDK package                                                    the runner zip
$pins = @{
    '0.10.0' = @{
        Sdk    = 'c4f157823f04fa7dc17a2ab1c6f0849c808fa94973cf35f203a6fde11350c0f6'
        Runner = 'c7ea81f88663cdce701f42220e045e773e6e8c8b9c30ab3563b05ecd19bd39f1'
    }
}
if (-not $pins.ContainsKey($version)) {
    throw "fetch.ps1: no digests for Astra '$version' (AstraVersion in $($proj.Name)): add its line to this script's table and to tools/fetch.sh"
}
$pin = $pins[$version]
$base = "https://github.com/mihailinl/astra-bepinex/releases/download/v$version"

function Fetch([string]$url, [string]$sha, [string]$file) {
    if (Test-Path $file) {
        $have = (Get-FileHash $file -Algorithm SHA256).Hash.ToLower()
        if ($have -eq $sha) { return }
    }
    Invoke-WebRequest -Uri $url -OutFile "$file.part" -UseBasicParsing
    $got = (Get-FileHash "$file.part" -Algorithm SHA256).Hash.ToLower()
    if ($got -ne $sha) {
        Remove-Item "$file.part" -Force
        throw "fetch.ps1: $url is not the file this repository pins (sha256 $sha, got $got)"
    }
    Move-Item "$file.part" $file -Force
}

New-Item -ItemType Directory -Force nuget-local, foundation | Out-Null
Fetch "$base/Astra.Unity.Sdk.$version.nupkg" $pin.Sdk "nuget-local/Astra.Unity.Sdk.$version.nupkg"
Fetch "$base/astra-gi.zip" $pin.Runner "foundation/astra-gi.zip"

if (Test-Path foundation/unpacked) { Remove-Item foundation/unpacked -Recurse -Force }
Expand-Archive -Path foundation/astra-gi.zip -DestinationPath foundation/unpacked -Force
Write-Host "fetched Astra ${version}: the SDK into nuget-local/, the foundation's astra-gi.zip into foundation/"
