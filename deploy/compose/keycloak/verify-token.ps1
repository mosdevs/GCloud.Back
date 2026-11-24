#Requires -Version 5.1
<#
.SYNOPSIS
  Obtain a GovCloud machine client token from local Keycloak (Development).

.DESCRIPTION
  POSTs client_credentials to the govcloud realm token endpoint. Prints success,
  access_token length, and aud/iss/exp from the JWT payload. Does not print the
  full token unless -ShowToken is set.

.PARAMETER KeycloakBaseUrl
  Base URL for Keycloak (default http://127.0.0.1:8080).

.PARAMETER ShowToken
  Print the full access_token (dev debugging only).

.EXIT CODES
  0 — token received
  1 — configuration, HTTP, or token error
#>
[CmdletBinding()]
param(
    [string]$KeycloakBaseUrl = 'http://127.0.0.1:8080',
    [switch]$ShowToken
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$ComposeDir = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$EnvFile = Join-Path $ComposeDir '.env'
$EnvExample = Join-Path $ComposeDir '.env.example'

function Read-DotEnvKeys {
    param([string[]]$Paths)

    $values = @{}
    foreach ($path in $Paths) {
        if (-not (Test-Path -LiteralPath $path)) {
            continue
        }
        Get-Content -LiteralPath $path | ForEach-Object {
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
            if (-not $values.ContainsKey($key)) {
                $values[$key] = $val
            }
        }
    }
    return $values
}

function Get-JwtPayloadJson {
    param([string]$Jwt)

    $parts = $Jwt.Split('.')
    if ($parts.Count -lt 2) {
        return $null
    }

    $segment = $parts[1]
    $segment = $segment.Replace('-', '+').Replace('_', '/')
    switch ($segment.Length % 4) {
        0 { }
        2 { $segment += '==' }
        3 { $segment += '=' }
        default { $segment += '===' }
    }

    $bytes = [Convert]::FromBase64String($segment)
    $json = [System.Text.Encoding]::UTF8.GetString($bytes)
    return $json | ConvertFrom-Json
}

function Fail([string]$Message) {
    Write-Error $Message
    exit 1
}

$envValues = Read-DotEnvKeys @($EnvFile, $EnvExample)
$secretKey = 'KEYCLOAK_MACHINE_CLIENT_SECRET'
if (-not $envValues.ContainsKey($secretKey) -or [string]::IsNullOrWhiteSpace($envValues[$secretKey])) {
    Fail "Missing $secretKey. Set it in deploy/compose/.env (copy from .env.example)."
}

$clientSecret = $envValues[$secretKey]
$tokenUrl = ($KeycloakBaseUrl.TrimEnd('/')) + '/realms/govcloud/protocol/openid-connect/token'
$body = @{
    grant_type    = 'client_credentials'
    client_id     = 'govcloud-machine'
    client_secret = $clientSecret
}

try {
    $response = Invoke-RestMethod -Method Post -Uri $tokenUrl -Body $body -ContentType 'application/x-www-form-urlencoded'
}
catch {
    $detail = $_.Exception.Message
    if ($_.ErrorDetails -and $_.ErrorDetails.Message) {
        $detail = $_.ErrorDetails.Message
    }
    Fail "Token request failed ($tokenUrl): $detail. Is Keycloak running and was the govcloud realm imported?"
}

if (-not $response.PSObject.Properties['access_token']) {
    Fail 'Response did not contain access_token. Check client secret and realm import.'
}

$accessToken = [string]$response.access_token
if ([string]::IsNullOrWhiteSpace($accessToken)) {
    Fail 'access_token was empty.'
}

Write-Host "OK: received access_token (length $($accessToken.Length))."

$payload = Get-JwtPayloadJson -Jwt $accessToken
if ($null -ne $payload) {
    $aud = if ($payload.PSObject.Properties['aud']) { $payload.aud } else { '(missing)' }
    if ($aud -is [System.Collections.IEnumerable] -and $aud -isnot [string]) {
        $aud = ($aud | ForEach-Object { [string]$_ }) -join ','
    }
    $iss = if ($payload.PSObject.Properties['iss']) { [string]$payload.iss } else { '(missing)' }
    $exp = if ($payload.PSObject.Properties['exp']) { [string]$payload.exp } else { '(missing)' }
    Write-Host "  aud: $aud"
    Write-Host "  iss: $iss"
    Write-Host "  exp: $exp"
}
else {
    Write-Host '  (Could not decode JWT payload; token may be opaque.)'
}

if ($ShowToken) {
    Write-Host "access_token: $accessToken"
}

exit 0