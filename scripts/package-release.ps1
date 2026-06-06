param(
    [string]$Configuration = "Release",
    [string]$Version = "dev",
    [string[]]$Platforms = @("x64", "x86", "ARM64"),
    [switch]$BuildInstaller
)

$ErrorActionPreference = "Stop"

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$releaseRoot = Join-Path $repoRoot "artifacts\release"
$publishRoot = Join-Path $repoRoot "artifacts\publish"

New-Item -ItemType Directory -Force -Path $releaseRoot | Out-Null
New-Item -ItemType Directory -Force -Path $publishRoot | Out-Null

function Find-InnoSetupCompiler {
    if ($env:ISCC_PATH -and (Test-Path $env:ISCC_PATH)) {
        return $env:ISCC_PATH
    }

    $candidates = @(
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "${env:ProgramFiles}\Inno Setup 6\ISCC.exe"
    )

    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path $candidate)) {
            return $candidate
        }
    }

    $command = Get-Command "ISCC.exe" -ErrorAction SilentlyContinue
    if ($command) {
        return $command.Source
    }

    return $null
}

dotnet restore (Join-Path $repoRoot "Winlight.sln")

foreach ($platform in $Platforms) {
    $rid = "win-$($platform.ToLowerInvariant())"
    $publishDir = Join-Path $publishRoot $rid
    $zipPath = Join-Path $releaseRoot "Winlight-$Version-$rid.zip"
    $checksumPath = "$zipPath.sha256"

    if (Test-Path $publishDir) {
        Remove-Item $publishDir -Recurse -Force
    }

    dotnet publish (Join-Path $repoRoot "Winlight\Winlight.csproj") `
        -c $Configuration `
        -p:Platform=$platform `
        -o $publishDir `
        --no-restore `
        --nologo

    if (Test-Path $zipPath) {
        Remove-Item $zipPath -Force
    }

    Compress-Archive -Path (Join-Path $publishDir "*") -DestinationPath $zipPath -Force
    $hash = Get-FileHash -Algorithm SHA256 -Path $zipPath
    "$($hash.Hash.ToLowerInvariant())  $(Split-Path $zipPath -Leaf)" | Set-Content -Path $checksumPath -Encoding ASCII
}

if ($BuildInstaller) {
    if (-not ($Platforms -contains "x64")) {
        throw "The installer currently requires the x64 publish output. Include x64 in -Platforms."
    }

    $iscc = Find-InnoSetupCompiler
    if (-not $iscc) {
        throw "Inno Setup compiler (ISCC.exe) was not found. Install Inno Setup 6 or set ISCC_PATH."
    }

    $installerScript = Join-Path $repoRoot "installer\Winlight.iss"
    $x64PublishDir = Join-Path $publishRoot "win-x64"
    & $iscc "/DMyAppVersion=$Version" "/DPublishDir=$x64PublishDir" $installerScript

    $installerPath = Join-Path $releaseRoot "Winlight-$Version-win-x64-setup.exe"
    if (-not (Test-Path $installerPath)) {
        throw "Expected installer output was not found: $installerPath"
    }

    $installerHash = Get-FileHash -Algorithm SHA256 -Path $installerPath
    "$($installerHash.Hash.ToLowerInvariant())  $(Split-Path $installerPath -Leaf)" | Set-Content -Path "$installerPath.sha256" -Encoding ASCII
}

Write-Host "Release artifacts written to $releaseRoot"
