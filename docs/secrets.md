# Secrets (SEC-11)

Committed configuration must not contain credentials, API keys, or connection strings with passwords.

## Local development

Use [.NET user secrets](https://learn.microsoft.com/en-us/aspnet/core/security/app-secrets) for each runnable app:

| Project | UserSecretsId |
|---------|----------------|
| GovCloud.Host | `8de6a5c6-289f-41e5-9bf1-b176c23878e3` |
| GovCloud.Ingestion.Worker | `dotnet-GovCloud.Ingestion.Worker-74232cdc-7acf-4c8e-a37d-db7cad95031d` |

Development Host runs on the machine (`dotnet run`), not in Compose. RabbitMQ is published on loopback by `deploy/compose/compose.yaml`. PostgreSQL is published on loopback only when `deploy/compose/compose.loopback-db.yaml` is included (`up.ps1` does that by default). The shapes below match `deploy/compose/.env.example`. If `deploy/compose/.env` overrides a password, use that value instead. Do not put these strings in `appsettings*.json`.

PostgreSQL has two logins. `POSTGRES_USER` (Development default `app`) is the cluster bootstrap superuser used by Compose init, Keycloak, and Flowable. It bypasses row level security. Host and Worker must not use it.

Runtime (`ConnectionStrings:Primary` on Host and Worker) is `govcloud_app`, password `GOVCLOUD_APP_PASSWORD`. With the loopback overlay and the Development placeholders:

```text
Host=127.0.0.1;Port=5432;Database=govcloud;Username=govcloud_app;Password=dev-only-change-me
```

Migrations (`ConnectionStrings:Migrator`, GovCloud.Migrator only) are `govcloud_migrator`, password `GOVCLOUD_MIGRATOR_PASSWORD`:

```text
Host=127.0.0.1;Port=5432;Database=govcloud;Username=govcloud_migrator;Password=dev-only-change-me
```

RabbitMQ (`ConnectionStrings:RabbitMq`):

```text
amqp://app:dev-only-change-me@127.0.0.1:5672/
```

`/` is the default virtual host. If the password contains `@`, `:`, or `#`, percent-encode it in the URI. `amqp` is the Development listener; `amqps` is accepted by the readiness check for a later TLS broker.

```powershell
dotnet user-secrets set "ConnectionStrings:Primary" "Host=127.0.0.1;Port=5432;Database=govcloud;Username=govcloud_app;Password=dev-only-change-me" --project src/GovCloud.Host
dotnet user-secrets set "ConnectionStrings:Primary" "Host=127.0.0.1;Port=5432;Database=govcloud;Username=govcloud_app;Password=dev-only-change-me" --project src/GovCloud.Ingestion.Worker
dotnet user-secrets set "ConnectionStrings:RabbitMq" "amqp://app:dev-only-change-me@127.0.0.1:5672/" --project src/GovCloud.Host
```

GovCloud.Migrator does not load user secrets. Set `ConnectionStrings__Migrator` in the environment when you run it.

The same values can be injected without writing user secrets:

```text
ConnectionStrings__Primary=Host=127.0.0.1;Port=5432;Database=govcloud;Username=govcloud_app;Password=dev-only-change-me
ConnectionStrings__Migrator=Host=127.0.0.1;Port=5432;Database=govcloud;Username=govcloud_migrator;Password=dev-only-change-me
ConnectionStrings__RabbitMq=amqp://app:dev-only-change-me@127.0.0.1:5672/
```

`/health/ready` stays Unhealthy (HTTP 503) while either value is missing or the dependency refuses the connection. `/health/live` does not use them.

Committed `appsettings.json` documents key names (for example `ConnectionStrings:Primary` and `ConnectionStrings:RabbitMq`, feature flags in `docs/configuration-flags.md`) with empty or safe non-secret defaults. Environment-specific files (`appsettings.Development.json`, `appsettings.Test.json`, `appsettings.Production.json`) must not contain passwords or connection strings with secrets — use user secrets locally and the platform store in deployed environments.

## CI and deployed environments

Inject secrets via environment variables or the platform secret store. ASP.NET Core maps `ConnectionStrings__Primary`, `ConnectionStrings__Migrator`, `ConnectionStrings__RabbitMq`, and other nested keys with `__` separators. Use distinct production passwords for the bootstrap superuser, `govcloud_migrator`, and `govcloud_app`. The Worker uses the same `ConnectionStrings:Primary` value as the Host.

Do not commit `.env` files, filled-in `appsettings.*.json`, or secrets inside `.csproj` files.