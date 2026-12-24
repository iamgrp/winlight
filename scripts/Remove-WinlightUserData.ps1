param(
    [switch]$Force,
    [switch]$SkipProcessStop,
    [switch]$KeepUserData,
    [switch]$WhatIf
)

$ErrorActionPreference = "Stop"

$appName = "Winlight"
$runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
$dataFolders = @()

if ($env:LOCALAPPDATA) {
    $dataFolders += Join-Path $env:LOCALAPPDATA $appName
}

if ($env:APPDATA) {
    $dataFolders += Join-Path $env:APPDATA $appName
}

function Write-Action {
    param([string]$Message)
    Write-Host $Message
}

function Remove-StartupEntry {
    if (-not (Test-Path $runKey)) {
        return
    }

    $entry = Get-ItemProperty -Path $runKey -Name $appName -ErrorAction SilentlyContinue
    if (-not $entry) {
        return
    }

    if ($WhatIf) {
        Write-Action "Would remove startup entry: $runKey\$appName"
        return
    }

    Remove-ItemProperty -Path $runKey -Name $appName -ErrorAction SilentlyContinue
    Write-Action "Removed startup entry."
}

function Stop-WinlightProcess {
    if ($SkipProcessStop) {
        return
    }

    $processes = Get-Process -Name $appName -ErrorAction SilentlyContinue
    foreach ($process in $processes) {
        if ($WhatIf) {
            Write-Action "Would stop Winlight process $($process.Id)."
            continue
        }

        Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
        # Its files stay locked until it has really closed.
        Wait-Process -Id $process.Id -Timeout 10 -ErrorAction SilentlyContinue
        Write-Action "Stopped Winlight process $($process.Id)."
    }
}

function Remove-DataFolders {
    foreach ($folder in ($dataFolders | Select-Object -Unique)) {
        if (-not (Test-Path -LiteralPath $folder)) {
            continue
        }

        if ($WhatIf) {
            Write-Action "Would delete $folder"
            continue
        }

        Remove-Item -LiteralPath $folder -Recurse -Force
        Write-Action "Deleted $folder"
    }
}

Write-Action "Winlight cleanup"
Write-Action ""

# Used by the uninstaller when the user keeps their data.
if ($KeepUserData) {
    Stop-WinlightProcess
    Remove-StartupEntry
    exit 0
}

Write-Action "This removes Winlight user data for the current Windows user:"
foreach ($folder in ($dataFolders | Select-Object -Unique)) {
    Write-Action "  $folder"
}

Write-Action ""
Write-Action "This deletes settings, logs, and the local search index. It does not delete files you indexed."
Write-Action ""

if (-not $Force -and -not $WhatIf) {
    $answer = Read-Host "Type DELETE to continue"
    if ($answer -ne "DELETE") {
        Write-Action "Cleanup cancelled."
        exit 1
    }
}

Stop-WinlightProcess
Remove-StartupEntry
Remove-DataFolders

Write-Action "Cleanup complete."
