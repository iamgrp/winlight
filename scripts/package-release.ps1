param(
    [string]$Configuration = "Release",
    [string]$Version = "dev",
    [string[]]$Platforms = @("x64", "x86", "ARM64"),
    [switch]$BuildInstaller,
    [ValidateSet("x64", "x86", "ARM64")]
    [string]$InstallerPlatform = "x64",
    [switch]$SkipZip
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
        "${env:ProgramFiles}\Inno Setup 6\ISCC.exe",
        "${env:LOCALAPPDATA}\Programs\Inno Setup 6\ISCC.exe"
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

# Tags such as v1.2.3 set the version shown in the file properties. Anything else, such as a branch build, is a dev build.
$assemblyVersion = if ($Version -match '^v?(\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?)$') { $Matches[1] } else { "0.0.0-dev" }
$Version = $Version -replace '[\\/:*?"<>|]', '-'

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
        -r $rid `
        -p:Platform=$platform `
        -p:Version=$assemblyVersion `
        -o $publishDir `
        --nologo
    if ($LASTEXITCODE -ne 0) {
        throw "Publishing $rid failed."
    }

    # Winlight.pri holds the compiled UI. Without its own copy of the Windows App Runtime the app does not start on a clean PC.
    foreach ($requiredFile in "Winlight.exe", "Winlight.pri", "coreclr.dll", "Microsoft.ui.xaml.dll", "Microsoft.WindowsAppRuntime.dll", "e_sqlite3.dll") {
        if (-not (Test-Path (Join-Path $publishDir $requiredFile))) {
            throw "The $rid build is missing $requiredFile."
        }
    }

    # Only on GitHub: on a developer's PC this would open their own Winlight data. ARM64 builds cannot run on x64.
    if ($env:GITHUB_ACTIONS -and $platform -ne "ARM64") {
        $app = Start-Process (Join-Path $publishDir "Winlight.exe") -PassThru
        $null = $app.Handle
        if ($app.WaitForExit(15000)) {
            throw "The $rid build closed right after starting (exit code $($app.ExitCode))."
        }
        Stop-Process -Id $app.Id -Force
        $app.WaitForExit()
    }

    if ($SkipZip) {
        continue
    }

    if (Test-Path $zipPath) {
        Remove-Item $zipPath -Force
    }

    Compress-Archive -Path (Join-Path $publishDir "*") -DestinationPath $zipPath -Force
    $hash = Get-FileHash -Algorithm SHA256 -Path $zipPath
    "$($hash.Hash.ToLowerInvariant())  $(Split-Path $zipPath -Leaf)" | Set-Content -Path $checksumPath -Encoding ASCII
}

if ($BuildInstaller) {
    if (-not ($Platforms -contains $InstallerPlatform)) {
        throw "The $InstallerPlatform installer needs the $InstallerPlatform build. Include $InstallerPlatform in -Platforms."
    }

    $iscc = Find-InnoSetupCompiler
    if (-not $iscc) {
        throw "Inno Setup compiler (ISCC.exe) was not found. Install Inno Setup 6 or set ISCC_PATH."
    }

    $installerScript = Join-Path $repoRoot "installer\Winlight.iss"
    $installerArch = $InstallerPlatform.ToLowerInvariant()
    $installerPublishDir = Join-Path $publishRoot "win-$installerArch"
    Write-Host "Building the $InstallerPlatform setup file."
    & $iscc /Q "/DMyAppVersion=$Version" "/DArch=$installerArch" "/DPublishDir=$installerPublishDir" $installerScript
    if ($LASTEXITCODE -ne 0) {
        throw "Building the installer failed."
    }

    $installerPath = Join-Path $releaseRoot "Winlight-$Version-win-$installerArch-setup.exe"
    if (-not (Test-Path $installerPath)) {
        throw "Expected installer output was not found: $installerPath"
    }

    $installerHash = Get-FileHash -Algorithm SHA256 -Path $installerPath
    "$($installerHash.Hash.ToLowerInvariant())  $(Split-Path $installerPath -Leaf)" | Set-Content -Path "$installerPath.sha256" -Encoding ASCII
}

Write-Host "Release artifacts written to $releaseRoot"
