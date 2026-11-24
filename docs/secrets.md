# Secrets (SEC-11)

Committed configuration must not contain credentials, API keys, or connection strings with passwords.

## Local development

Use [.NET user secrets](https://learn.microsoft.com/en-us/aspnet/core/security/app-secrets) for each runnable app:

| Project | UserSecretsId |
|---------|----------------|
| GovCloud.Host | `8de6a5c6-289f-41e5-9bf1-b176c23878e3` |
| GovCloud.Ingestion.Worker | `dotnet-GovCloud.Ingestion.Worker-74232cdc-7acf-4c8e-a37d-db7cad95031d` |

Example (stage 2 Postgres, not wired yet):

```bash
dotnet user-secrets set "ConnectionStrings:Primary" "Host=localhost;Database=govcloud;Username=app;Password=***" --project src/GovCloud.Host
```

`appsettings.json` and `appsettings.Development.json` stay limited to non-secret defaults (for example logging).

## CI and deployed environments

Inject secrets via environment variables or the platform secret store. ASP.NET Core maps `ConnectionStrings__Primary` and nested keys with `__` separators.

Do not commit `.env` files, filled-in `appsettings.*.json`, or secrets inside `.csproj` files.