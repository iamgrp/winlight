<#
.SYNOPSIS
Builds Winlight from this folder and installs it for the current Windows user.
.PARAMETER Platform
x64, x86 or ARM64. Leave it out to use the one that fits this PC.
#>
param(
    [ValidateSet("x64", "x86", "ARM64")]
    [string]$Platform
)

$ErrorActionPreference = "Stop"

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$uninstallKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{69C0EE65-A737-4C32-B731-0B4D780E7588}_is1"

function Get-PcPlatform {
    # Windows stores the PC's own type here. Asking the current process can give the type it is emulated as.
    $key = "HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Environment"
    switch ((Get-ItemProperty -Path $key -ErrorAction SilentlyContinue).PROCESSOR_ARCHITECTURE) {
        "AMD64" { return "x64" }
        "ARM64" { return "ARM64" }
        "x86" { return "x86" }
    }

    return $null
}

function Read-Platform {
    Write-Host "Could not tell which processor this PC has. Settings > System > About shows it under 'System type'."
    Write-Host "  1. x64    most Intel and AMD PCs"
    Write-Host "  2. ARM64  for example Snapdragon"
    Write-Host "  3. x86    32-bit Windows"
    while ($true) {
        switch (Read-Host "Type 1, 2 or 3") {
            "1" { return "x64" }
            "2" { return "ARM64" }
            "3" { return "x86" }
        }
    }
}

function Install-Tool {
    param([string]$Name, [string]$WingetId, [string]$Url)

    if (-not (Get-Command winget -ErrorAction SilentlyContinue)) {
        throw "$Name is missing. Install it from $Url and run this script again."
    }

    if ((Read-Host "$Name is missing. Install it now? (y/n)") -notmatch '^\s*y') {
        throw "$Name is needed to build Winlight. You can also get it from $Url."
    }

    winget install --id $WingetId --exact --source winget | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw "Installing $Name failed. Install it from $Url and run this script again."
    }

    # This window does not see changes to PATH on its own.
    $env:Path = @($env:Path, [Environment]::GetEnvironmentVariable("Path", "Machine"), [Environment]::GetEnvironmentVariable("Path", "User")) -join ";"
}

function Test-DotNetSdk {
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        return $false
    }

    # Fails when no installed SDK is new enough for global.json. Its error text must not stop the script.
    Push-Location $repoRoot
    try {
        $ErrorActionPreference = "Continue"
        dotnet --version 2>&1 | Out-Null
        return $LASTEXITCODE -eq 0
    }
    finally {
        Pop-Location
    }
}

function Test-InnoSetup {
    $folders = "${env:ProgramFiles(x86)}\Inno Setup 6", "$env:ProgramFiles\Inno Setup 6", "$env:LOCALAPPDATA\Programs\Inno Setup 6"
    return [bool](($env:ISCC_PATH -and (Test-Path $env:ISCC_PATH)) `
        -or ($folders | Where-Object { Test-Path (Join-Path $_ "ISCC.exe") }) `
        -or (Get-Command ISCC.exe -ErrorAction SilentlyContinue))
}

function Get-InstallFolder {
    $folder = (Get-ItemProperty -Path $uninstallKey -ErrorAction SilentlyContinue).InstallLocation
    if ($folder) {
        return $folder.TrimEnd("\")
    }

    return "$env:LOCALAPPDATA\Programs\Winlight"
}

if (-not $Platform) {
    $Platform = Get-PcPlatform
    if (-not $Platform) {
        $Platform = Read-Platform
    }
}

if (-not (Test-DotNetSdk)) {
    Install-Tool "The .NET 10 SDK" "Microsoft.DotNet.SDK.10" "https://dotnet.microsoft.com/download/dotnet/10.0"
}

if (-not (Test-InnoSetup)) {
    Install-Tool "Inno Setup 6" "JRSoftware.InnoSetup" "https://jrsoftware.org/isinfo.php"
}

$version = ([xml](Get-Content (Join-Path $repoRoot "Winlight\Winlight.csproj"))).SelectSingleNode("//Version").InnerText
Write-Host "Building Winlight $version for $Platform. This takes a few minutes."
Push-Location $repoRoot
try {
    & (Join-Path $PSScriptRoot "package-release.ps1") -Version $version -Platforms $Platform -InstallerPlatform $Platform -BuildInstaller -SkipZip
}
finally {
    Pop-Location
}

# Setup cannot replace the files of a running Winlight.
$program = Join-Path (Get-InstallFolder) "Winlight.exe"
Get-Process Winlight -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $program } | ForEach-Object {
    Write-Host "Closing Winlight to update it."
    Stop-Process -Id $_.Id -Force
    Wait-Process -Id $_.Id -Timeout 10 -ErrorAction SilentlyContinue
}

Write-Host "Installing Winlight."
$setup = Join-Path $repoRoot "artifacts\release\Winlight-$version-win-$($Platform.ToLowerInvariant())-setup.exe"
$process = Start-Process -FilePath $setup -ArgumentList "/SILENT", "/NORESTART" -Wait -PassThru
if ($process.ExitCode -ne 0) {
    throw "Setup did not finish (exit code $($process.ExitCode)). You can run it yourself: $setup"
}

Start-Process -FilePath (Join-Path (Get-InstallFolder) "Winlight.exe")
Write-Host "Winlight $version is installed and running. To uninstall it, search for 'Uninstall Winlight' in the Start menu."
