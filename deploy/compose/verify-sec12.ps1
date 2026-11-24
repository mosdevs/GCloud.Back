#Requires -Version 5.1
<#
.SYNOPSIS
  SEC-12 (plan.md stage 2): PostgreSQL must not publish host ports in pseudo-ops Compose.

.DESCRIPTION
  Fails if the postgres service in compose.yaml defines any host port mapping,
  and (when the stack is running) if the postgres container has published ports.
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

    foreach ($name in $containers) {
        $portOut = docker port $name 2>&1
        if ($LASTEXITCODE -eq 0 -and ($portOut | Measure-Object -Line).Lines -gt 0) {
            Fail "SEC-12 violation: container '$name' publishes host ports: $portOut"
        }

        $bindings = docker inspect $name --format '{{json .HostConfig.PortBindings}}' 2>&1
        if ($LASTEXITCODE -ne 0) {
            Fail "docker inspect failed for $name : $bindings"
        }
        if ($bindings -and $bindings -ne '{}' -and $bindings -ne 'null') {
            Fail "SEC-12 violation: $name HostConfig.PortBindings = $bindings"
        }
    }

    Write-Host 'OK: postgres has no host port mappings (SEC-12).'
    exit 0
}
finally {
    Pop-Location
}