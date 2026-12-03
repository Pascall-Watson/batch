param(
    [Parameter(Mandatory)][string]$OutputPath,
    [Parameter(Mandatory)][string]$Version,
    [string]$BuildId = 'local',
    [string]$InstallPath = 'C:\Program Files\Pascall-Watson\Batch'
)

$ErrorActionPreference = 'Stop'

$directory = Split-Path -Path $OutputPath -Parent
if (-not [string]::IsNullOrWhiteSpace($directory)) {
    $null = New-Item -ItemType Directory -Path $directory -Force
}

$manifest = [ordered]@{
    schemaVersion          = '1.0'
    tool                   = 'batch'
    version                = $Version
    buildId                = $BuildId
    installPath            = $InstallPath
    supportedRevitVersions = @('2024', '2025', '2026', '2027')
    generatedUtc           = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
}

$json = $manifest | ConvertTo-Json -Depth 4
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText($OutputPath, $json + "`n", $utf8NoBom)
Write-Host "Generated Batch manifest: $OutputPath (version=$Version, buildId=$BuildId)"
