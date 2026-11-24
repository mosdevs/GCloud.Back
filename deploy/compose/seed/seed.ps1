#Requires -Version 5.1
<#
.SYNOPSIS
  Validate Development-oriented compose env for Keycloak bootstrap admin (no data import).

.DESCRIPTION
  Confirms deploy/compose/.env exists and KEYCLOAK_* variables are set for Development.
  Does not seed business data or import Keycloak realms.
#>
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$ComposeDir = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$EnvFile = Join-Path $ComposeDir '.env'

if (-not (Test-Path -LiteralPath $EnvFile)) {
    Write-Error "Missing $EnvFile. Run deploy/compose/up.ps1 or copy .env.example to .env first."
    exit 1
}

$values = @{}
Get-Content -LiteralPath $EnvFile | ForEach-Object {
    $line = $_.Trim()
    if ($line.Length -eq 0 -or $line.StartsWith('#')) {
        return
    }
    $eq = $line.IndexOf('=')
    if ($eq -lt 1) {
        return
    }
    $key = $line.Substring(0, $eq).Trim()
    $val = $line.Substring($eq + 1).Trim()
    $values[$key] = $val
}

foreach ($required in @('KEYCLOAK_ADMIN', 'KEYCLOAK_ADMIN_PASSWORD')) {
    if (-not $values.ContainsKey($required) -or [string]::IsNullOrWhiteSpace($values[$required])) {
        Write-Error "Development seed expects $required in .env. Test/Production templates leave these empty."
        exit 1
    }
}

Write-Host 'OK: Development Keycloak bootstrap variables are set.'
Write-Host 'No business seed runs here — see README.md for what Keycloak bootstrap means.'