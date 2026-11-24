#Requires -Version 5.1
<#
.SYNOPSIS
  Stop local Development infrastructure (compose project gcloud-dev).

.PARAMETER RemoveVolumes
  Pass -RemoveVolumes to run docker compose down -v (deletes named dev volumes).

.EXAMPLE
  .\deploy\compose\down.ps1
  .\deploy\compose\down.ps1 -RemoveVolumes
#>
[CmdletBinding()]
param(
    [switch]$RemoveVolumes
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$ComposeDir = $PSScriptRoot
$ComposeFile = Join-Path $ComposeDir 'compose.yaml'
$LoopbackFile = Join-Path $ComposeDir 'compose.loopback-db.yaml'
$ComposeFileArgs = @('-f', $ComposeFile)
if (Test-Path -LiteralPath $LoopbackFile) {
    # Same project as up.ps1. The overlay adds no service; it only publishes loopback Postgres.
    $ComposeFileArgs += @('-f', $LoopbackFile)
}

Push-Location $ComposeDir
try {
    if ($RemoveVolumes.IsPresent) {
        Write-Host '==> docker compose down -v (removing volumes)'
        docker compose @ComposeFileArgs down -v
    }
    else {
        Write-Host '==> docker compose down (volumes preserved)'
        docker compose @ComposeFileArgs down
    }

    if ($LASTEXITCODE -ne 0) {
        Write-Error 'docker compose down failed.'
        exit 1
    }
}
finally {
    Pop-Location
}