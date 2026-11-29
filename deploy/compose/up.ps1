#Requires -Version 5.1
<#
.SYNOPSIS
  Start local Development infrastructure (compose project gcloud-dev).

.DESCRIPTION
  Ensures deploy/compose/.env exists (copied from .env.example when missing, never overwrites),
  runs docker compose up -d, waits for health, prints next steps for GovCloud.Host.

  By default the Development loopback overlay is included so PostgreSQL is published on
  127.0.0.1:5432 for a Host process started with dotnet run. Base compose.yaml itself
  still has no postgres host port (SEC-12). Pass -NoLoopbackDatabase for that pseudo-ops shape.

.PARAMETER NoLoopbackDatabase
  Start compose.yaml only. PostgreSQL is not published on the host.

.EXAMPLE
  .\deploy\compose\up.ps1

.EXAMPLE
  .\deploy\compose\up.ps1 -NoLoopbackDatabase
#>
[CmdletBinding()]
param(
    [switch]$NoLoopbackDatabase
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$ComposeDir = $PSScriptRoot
$ComposeFile = Join-Path $ComposeDir 'compose.yaml'
$LoopbackFile = Join-Path $ComposeDir 'compose.loopback-db.yaml'
$EnvFile = Join-Path $ComposeDir '.env'
$EnvExample = Join-Path $ComposeDir '.env.example'
$RepoRoot = (Resolve-Path (Join-Path $ComposeDir '..\..')).Path
$HostProject = Join-Path $RepoRoot 'src\GovCloud.Host\GovCloud.Host.csproj'
$WaitSeconds = 300
$ComposeFileArgs = @('-f', $ComposeFile)

function Write-Step([string]$Message) {
    Write-Host "==> $Message"
}

if (-not (Test-Path -LiteralPath $ComposeFile)) {
    Write-Error "Missing compose file: $ComposeFile"
    exit 1
}

if (-not (Test-Path -LiteralPath $EnvExample)) {
    Write-Error "Missing example env file: $EnvExample"
    exit 1
}

if ($NoLoopbackDatabase) {
    Write-Step 'Pseudo-ops: compose.yaml only (PostgreSQL has no host port).'
}
else {
    if (-not (Test-Path -LiteralPath $LoopbackFile)) {
        Write-Error "Missing loopback overlay: $LoopbackFile"
        exit 1
    }

    $ComposeFileArgs += @('-f', $LoopbackFile)
    Write-Step 'Development overlay: PostgreSQL on 127.0.0.1:5432 (compose.loopback-db.yaml).'
}

if (-not (Test-Path -LiteralPath $EnvFile)) {
    Write-Step "Creating $EnvFile from .env.example (Development placeholders)."
    Copy-Item -LiteralPath $EnvExample -Destination $EnvFile
}
else {
    Write-Step "Using existing $EnvFile"
}

Push-Location $ComposeDir
try {
    Write-Step "docker compose up -d"
    docker compose @ComposeFileArgs up -d
    if ($LASTEXITCODE -ne 0) {
        Write-Error 'docker compose up failed.'
        exit 1
    }

    Write-Step "Waiting up to ${WaitSeconds}s for services to become healthy (or complete one-shot jobs)..."
    $deadline = (Get-Date).AddSeconds($WaitSeconds)
    $services = @(
        'postgres',
        'rabbitmq',
        'keycloak',
        'minio',
        'opensearch',
        'flowable',
        'mailpit'
    )

    while ((Get-Date) -lt $deadline) {
        $allOk = $true
        $rows = @(docker compose @ComposeFileArgs ps --format json 2>$null | ForEach-Object {
                if ([string]::IsNullOrWhiteSpace($_)) { return }
                $_ | ConvertFrom-Json
            })

        foreach ($service in $services) {
            $status = $rows | Where-Object { $_.Service -eq $service } | Select-Object -First 1
            if ($null -eq $status) {
                $allOk = $false
                continue
            }

            $health = [string]$status.Health
            $state = [string]$status.State
            if ($health.Length -gt 0) {
                if ($health -notmatch 'healthy') {
                    $allOk = $false
                }
            }
            elseif ($state -ne 'running') {
                $allOk = $false
            }
        }

        $bootstrap = $rows | Where-Object { $_.Service -eq 'postgres-bootstrap' } | Select-Object -First 1
        if ($null -eq $bootstrap) {
            $allOk = $false
        }
        elseif ($bootstrap.State -eq 'running') {
            $allOk = $false
        }
        elseif ($bootstrap.State -eq 'exited' -and $null -ne $bootstrap.ExitCode -and [int]$bootstrap.ExitCode -ne 0) {
            Write-Error "postgres-bootstrap exited with code $($bootstrap.ExitCode)."
            exit 1
        }

        if ($allOk) {
            break
        }

        Start-Sleep -Seconds 5
    }

    Write-Host ''
    Write-Step 'Compose status:'
    docker compose @ComposeFileArgs ps

    Write-Host ''
    Write-Host 'Next steps:'
    Write-Host '  Connection strings stay empty in appsettings. Set user secrets (values must match deploy/compose/.env).'
    Write-Host '  Placeholders below match .env.example. If .env overrides a password, use that password instead.'
    Write-Host "  dotnet user-secrets set `"ConnectionStrings:Primary`" `"Host=127.0.0.1;Port=5432;Database=govcloud;Username=govcloud_app;Password=dev-only-change-me`" --project `"$HostProject`""
    Write-Host '  Migrations use ConnectionStrings:Migrator as govcloud_migrator (see docs/secrets.md). Do not point Primary at POSTGRES_USER.'
    Write-Host "  dotnet user-secrets set `"ConnectionStrings:RabbitMq`" `"amqp://app:dev-only-change-me@127.0.0.1:5672/`" --project `"$HostProject`""
    Write-Host "  1. From repo root: dotnet run --project `"$HostProject`""
    Write-Host '  2. URL is often http://localhost:5204 (src/GovCloud.Host/Properties/launchSettings.json), or whatever dotnet run prints.'
    Write-Host '  3. GET /health/live — process only.'
    Write-Host '  4. GET /health/ready — 200 only when PostgreSQL and RabbitMQ are both up. Missing strings or a down dependency return 503.'
    if ($NoLoopbackDatabase) {
        Write-Host '  5. This start did not publish PostgreSQL. Host on the machine cannot open Host=127.0.0.1:5432 until you rerun up.ps1 without -NoLoopbackDatabase.'
    }
    else {
        Write-Host '  5. PostgreSQL is on 127.0.0.1:5432 for the host process. Pseudo-ops (no host DB port): .\up.ps1 -NoLoopbackDatabase'
        Write-Host '     verify-sec12.ps1 checks base compose.yaml only. A 127.0.0.1 publish from this overlay is not a public bind.'
    }
    Write-Host '  6. Keycloak admin (Development): bootstrap user from KEYCLOAK_ADMIN in .env — see deploy/compose/seed/README.md'
    Write-Host '  Backup commands: docs/ops/backup.md'
    Write-Host ''
    Write-Host "Down: $ComposeDir\down.ps1"
}
finally {
    Pop-Location
}