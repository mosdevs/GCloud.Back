#Requires -Version 5.1
<#
.SYNOPSIS
  SEC-12 (plan.md stage 2): PostgreSQL must not publish host ports in pseudo-ops Compose.

.DESCRIPTION
  Fails if the postgres service in compose.yaml defines any host port mapping.
  The rendered file is always the base compose.yaml. compose.loopback-db.yaml is not an input.
  When the gcloud-dev postgres container is running, a publish on 0.0.0.0 or any
  address other than 127.0.0.1 fails. Loopback-only means the Development overlay
  is active; that is not a public bind. Pseudo-ops is up.ps1 -NoLoopbackDatabase.
  RabbitMQ loopback bindings are intentionally out of scope for this check.

.EXIT CODES
  0 — SEC-12 satisfied for PostgreSQL
  1 — violation or check error
#>
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$ComposeDir = $PSScriptRoot
$ComposeFile = Join-Path $ComposeDir 'compose.yaml'
$ProjectName = 'gcloud-dev'

function Fail([string]$Message) {
    Write-Error $Message
    exit 1
}

if (-not (Test-Path -LiteralPath $ComposeFile)) {
    Fail "Missing compose file: $ComposeFile"
}

Push-Location $ComposeDir
try {
    $rendered = docker compose -f $ComposeFile config 2>&1
    if ($LASTEXITCODE -ne 0) {
        Fail "docker compose config failed: $rendered"
    }

    $inPostgres = $false
    $depth = 0
    foreach ($line in ($rendered -split "`n")) {
        if ($line -match '^\s{2}postgres:\s*$') {
            $inPostgres = $true
            $depth = 0
            continue
        }
        if ($inPostgres -and $line -match '^\s{2}[a-z0-9_-]+:\s*$' -and $line -notmatch '^\s{2}postgres:\s*$') {
            break
        }
        if ($inPostgres -and $line -match '^\s{4}ports:\s*$') {
            Fail 'SEC-12 violation: postgres service defines ports in rendered compose config.'
        }
    }

    $containers = @(docker ps -a --filter "label=com.docker.compose.project=$ProjectName" --filter "label=com.docker.compose.service=postgres" --format '{{.Names}}' 2>$null)
    if ($containers.Count -eq 0) {
        Write-Host 'OK (static): postgres has no ports in compose.yaml.'
        Write-Host 'Note: stack not running; runtime port check skipped.'
        exit 0
    }

    $loopbackOverlay = $false
    foreach ($name in $containers) {
        $bindings = docker inspect $name --format '{{json .HostConfig.PortBindings}}' 2>&1
        if ($LASTEXITCODE -ne 0) {
            Fail "docker inspect failed for $name : $bindings"
        }

        if (-not $bindings -or $bindings -eq '{}' -or $bindings -eq 'null') {
            continue
        }

        $parsed = $bindings | ConvertFrom-Json
        $public = @()
        foreach ($property in $parsed.PSObject.Properties) {
            foreach ($binding in @($property.Value)) {
                if ($null -eq $binding) {
                    continue
                }

                $hostIp = [string]$binding.HostIp
                if ($hostIp -ne '127.0.0.1') {
                    $public += "$($property.Name)->${hostIp}:$($binding.HostPort)"
                }
            }
        }

        if ($public.Count -gt 0) {
            Fail "SEC-12 violation: container '$name' publishes non-loopback ports: $($public -join ', '). Bindings: $bindings"
        }

        $loopbackOverlay = $true
        Write-Host "Note: $name publishes 127.0.0.1 only (Development overlay compose.loopback-db.yaml)."
    }

    if ($loopbackOverlay) {
        Write-Host 'OK: base compose.yaml has no postgres ports. Running container is loopback-only, not a public bind.'
        Write-Host 'Pseudo-ops check: .\up.ps1 -NoLoopbackDatabase  (compose.yaml without the overlay).'
    }
    else {
        Write-Host 'OK: postgres has no host port mappings (SEC-12).'
    }

    exit 0
}
finally {
    Pop-Location
}