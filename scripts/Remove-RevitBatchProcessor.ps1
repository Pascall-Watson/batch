<#
.SYNOPSIS
    Removes legacy per-user traces of Revit Batch Processor (BatchRvt) from this user profile.

.DESCRIPTION
    Supports two modes:

    1. Default (full legacy per-user cleanup):
       Removes everything installed or created by the legacy per-user Inno installer
       and its runtime data:
         * %LOCALAPPDATA%\RevitBatchProcessor            (legacy main install dir)
         * %APPDATA%\Autodesk\Revit\Addins\<year>\BatchRvt            (addin folders)
         * %APPDATA%\Autodesk\Revit\Addins\<year>\BatchRvtAddin<year>.addin (manifests,
           including legacy versions 2015-2027 left by older installers)
         * %APPDATA%\BatchRvt                            (legacy GUI settings)
         * %LOCALAPPDATA%\BatchRvt                       (legacy script/session data + logs)
         * Start Menu shortcut group "Revit Batch Processor"
         * HKCU uninstall registry key {B5CA57EA-7BB2-4620-916C-AE98376C1EF1}_is1

    2. -UserProfileCleanup (Intune Proactive Remediation / Active Setup mode):
       Safely removes stale per-user add-ins and binaries ONLY when the per-machine
       WiX v4 MSI installation is detected (HKLM\SOFTWARE\Pascall-Watson\Batch).
       Prevents duplicate BatchRvt add-in dialogs in Revit 2024-2027 while preserving
       user settings and logs (%APPDATA%\Pascall-Watson\Batch, %LOCALAPPDATA%\Pascall-Watson\Batch,
       and legacy BatchRvt settings folders for first-run migration).

.PARAMETER UserProfileCleanup
    Runs in user-context migration cleanup mode. Requires HKLM\SOFTWARE\Pascall-Watson\Batch
    to be present; removes legacy per-user Revit 2024-2027 BatchRvt add-in manifests/folders,
    %LOCALAPPDATA%\RevitBatchProcessor, legacy Start Menu shortcut, and HKCU Inno uninstall key
    without touching user settings or logs.

.PARAMETER WhatIf
    Shows what would be deleted without deleting anything.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\Remove-RevitBatchProcessor.ps1 -WhatIf
    powershell -ExecutionPolicy Bypass -File .\Remove-RevitBatchProcessor.ps1
    powershell -ExecutionPolicy Bypass -File .\Remove-RevitBatchProcessor.ps1 -UserProfileCleanup
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [switch]$UserProfileCleanup
)

$ErrorActionPreference = 'Continue'

function Test-PerMachineBatchInstalled {
    try {
        $baseKey = [Microsoft.Win32.RegistryKey]::OpenBaseKey(
            [Microsoft.Win32.RegistryHive]::LocalMachine,
            [Microsoft.Win32.RegistryView]::Registry64
        )
        try {
            $subKey = $baseKey.OpenSubKey('SOFTWARE\Pascall-Watson\Batch')
            if ($null -eq $subKey) { return $false }
            try {
                $installPath = $subKey.GetValue('InstallPath')
                return -not [string]::IsNullOrWhiteSpace([string]$installPath)
            }
            finally {
                $subKey.Dispose()
            }
        }
        finally {
            $baseKey.Dispose()
        }
    }
    catch {
        return Test-Path -LiteralPath 'HKLM:\SOFTWARE\Pascall-Watson\Batch'
    }
}

if ($UserProfileCleanup -and -not (Test-PerMachineBatchInstalled)) {
    Write-Host 'Per-machine Pascall-Watson Batch installation not detected (HKLM\SOFTWARE\Pascall-Watson\Batch). Skipping user-profile cleanup.' -ForegroundColor Yellow
    exit 0
}

# --- Safety: Revit must be closed -------------------------------------------------
# Note: RevitAccelerator is a background preload service and does not lock addin
# files, so it is intentionally not checked here.
$revitProcesses = Get-Process -Name 'Revit' -ErrorAction SilentlyContinue
if ($revitProcesses) {
    Write-Warning 'Revit is currently running. Close all Revit instances before running this script.'
    $revitProcesses | ForEach-Object { Write-Warning ("  PID {0}: {1}" -f $_.Id, $_.ProcessName) }
    exit 1
}

$script:removedCount = 0
$script:failedCount  = 0

# $PSCmdlet is $null when the script body is executed via Invoke-Expression/iex
# (e.g. to bypass AppLocker path rules). Fall back to "always proceed" in that case.
function Test-ShouldProcess {
    param(
        [Parameter(Mandatory)][string]$Target,
        [Parameter(Mandatory)][string]$Action
    )
    if ($null -ne $PSCmdlet) {
        return $PSCmdlet.ShouldProcess($Target, $Action)
    }

    if ($WhatIfPreference) {
        Write-Host "What if: Performing the operation `"$Action`" on target `"$Target`"." -ForegroundColor Yellow
        return $false
    }

    return $true
}

function Remove-ItemSafely {
    param(
        [Parameter(Mandatory)][string]$Path,
        [string]$Description = ''
    )
    if (-not (Test-Path -LiteralPath $Path)) {
        Write-Verbose "Not present: $Path"
        return
    }
    $label = if ($Description) { $Description } else { $Path }
    if (Test-ShouldProcess -Target $Path -Action "Remove $label") {
        try {
            Remove-Item -LiteralPath $Path -Recurse -Force -ErrorAction Stop
            Write-Host "[REMOVED] $Path" -ForegroundColor Green
            $script:removedCount++
        }
        catch {
            Write-Warning "[FAILED]  $Path -- $($_.Exception.Message)"
            $script:failedCount++
        }
    }
}

Write-Host ''
if ($UserProfileCleanup) {
    Write-Host '=== Revit Batch Processor user-profile legacy cleanup (per-machine migration) ===' -ForegroundColor Cyan
}
else {
    Write-Host '=== Revit Batch Processor cleanup ===' -ForegroundColor Cyan
}

# --- 1. Legacy per-user install directory ------------------------------------------
Remove-ItemSafely -Path (Join-Path $env:LOCALAPPDATA 'RevitBatchProcessor') `
                  -Description 'Legacy per-user install directory'

# --- 2. Legacy per-user Revit addin folders + manifest files -----------------------
$addinsRoot = Join-Path $env:APPDATA 'Autodesk\Revit\Addins'
if (Test-Path -LiteralPath $addinsRoot) {
    $yearDirs = if ($UserProfileCleanup) {
        @('2024', '2025', '2026', '2027') |
            ForEach-Object { Join-Path $addinsRoot $_ } |
            Where-Object { Test-Path -LiteralPath $_ -PathType Container } |
            ForEach-Object { Get-Item -LiteralPath $_ }
    }
    else {
        Get-ChildItem -LiteralPath $addinsRoot -Directory -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -match '^\d{4}$' }
    }

    foreach ($yearDir in $yearDirs) {
        Remove-ItemSafely -Path (Join-Path $yearDir.FullName 'BatchRvt') `
                          -Description "Per-user addin folder (Revit $($yearDir.Name))"
        Get-ChildItem -LiteralPath $yearDir.FullName -Filter 'BatchRvt*.addin' -File -ErrorAction SilentlyContinue |
            ForEach-Object {
                Remove-ItemSafely -Path $_.FullName `
                                  -Description "Per-user addin manifest (Revit $($yearDir.Name))"
            }
    }
}
else {
    Write-Verbose "Not present: $addinsRoot"
}

# --- 3. Legacy runtime data written by the app (skipped in -UserProfileCleanup) ----
if (-not $UserProfileCleanup) {
    Remove-ItemSafely -Path (Join-Path $env:APPDATA 'BatchRvt') `
                      -Description 'Legacy GUI settings (BatchRvtGui.Settings.json)'
    Remove-ItemSafely -Path (Join-Path $env:LOCALAPPDATA 'BatchRvt') `
                      -Description 'Legacy script/session data and logs'
}

# --- 4. Legacy per-user Start Menu shortcut group -----------------------------------
Remove-ItemSafely -Path (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Revit Batch Processor') `
                  -Description 'Legacy per-user Start Menu shortcut group'

# --- 5. Legacy HKCU Inno uninstall registry key -------------------------------------
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{B5CA57EA-7BB2-4620-916C-AE98376C1EF1}_is1'
if (Test-Path -LiteralPath $uninstallKey) {
    if (Test-ShouldProcess -Target $uninstallKey -Action 'Remove legacy Inno uninstall registry key') {
        try {
            Remove-Item -LiteralPath $uninstallKey -Recurse -Force -ErrorAction Stop
            Write-Host "[REMOVED] $uninstallKey" -ForegroundColor Green
            $script:removedCount++
        }
        catch {
            Write-Warning "[FAILED]  $uninstallKey -- $($_.Exception.Message)"
            $script:failedCount++
        }
    }
}
else {
    Write-Verbose "Not present: $uninstallKey"
}

# --- Summary -------------------------------------------------------------------------
Write-Host ''
Write-Host ("Done. Removed: {0}  Failed: {1}" -f $script:removedCount, $script:failedCount) -ForegroundColor Cyan
if ($script:failedCount -gt 0) {
    Write-Warning 'Some items could not be removed. Check that no files are locked (Revit/Explorer) and re-run.'
    exit 1
}
