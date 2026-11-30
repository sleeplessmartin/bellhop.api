# CLAUDE.md

ASP.NET Core resource-server API on .NET 11, storing data in PostgreSQL. Setup, running and deployment
are covered in README.md; this file holds the rules and pitfalls that aren't obvious from the code.

## Commands

- Everything for local dev: `make up` / `make down` (logic in `scripts/dev.sh`; `make` lists targets).
  Keep `scripts/dev.sh` compatible with bash 3.2 (macOS default): no associative arrays or `${var,,}`.
  Background processes must `exec` with all stdio redirected so `$!` is the real PID and no pipe stays open.
- Build: `dotnet build` (warnings are errors)
- Test: `dotnet test`. Docker must be running: all integration tests use one Testcontainers Postgres
  (`postgres:17-alpine`, an xunit assembly fixture); each test class creates its own database via
  `PostgresFixture.CreateDatabaseAsync`. No Keycloak needed.
- Run: `docker compose up -d` then `dotnet run --project src/Api` (http://localhost:5080). Requires the
  `ApiKey:Key` and `ConnectionStrings:Bellhop` user-secrets, or the API refuses to start.
- Postgres is required to run, locally too: Postgres.app on 5432
  (`psql` at `/Applications/Postgres.app/Contents/Versions/latest/bin/psql`), or
  `docker compose --profile postgres up -d` on 5433. Seed: `db/seed/dev-items.sql`.
- Migrations in production: `dotnet Bellhop.Api.dll migrate` (Fly `release_command`). It uses
  `ConnectionStrings:BellhopMigrator` when set, else `ConnectionStrings:Bellhop`.

## Architecture rules

- Dependencies: `Api → Application ← Infrastructure`; `Api → Infrastructure` only for `AddPersistence()`
  and `MigrateDatabaseAsync()`.
- Application has zero package dependencies. Keep it that way.
- No MediatR, AutoMapper, CQRS or generic repository. Use cases are plain classes (`CreateItemUseCase`).
- Validation lives in Application (`CreateItemValidator`), not in the Api. Error keys are camelCase JSON names.
- PostgreSQL is the only storage. Keep `IItemRepository` in Application so a different provider would
  need no changes to Api endpoints or Application.
- Postgres settings live under `Database:*`; connection strings under `ConnectionStrings:*`. Startup
  migrations (`Database:ApplyMigrationsOnStartup`) are on only in Development.
- Postgres access is plain Npgsql with parameterized SQL. No EF Core/Dapper. `NpgsqlDataSource` and the
  repository are singletons.
- Schema changes = a new `src/Infrastructure/Persistence/Postgres/Migrations/NNNN_name.sql` (embedded resource).
  Never edit an applied migration. Seed data stays in `db/seed/`, never in migrations.
- Package versions are managed centrally in `Directory.Packages.props`. Don't put versions in `.csproj` files.

## Pitfalls

- Tests run on Microsoft.Testing.Platform (opted in via `global.json`) because xunit.v3 4.x requires it.
  Do not add `Microsoft.NET.Test.Sdk` or `xunit.runner.visualstudio`.
- NuGet NU1510 ("package will not be pruned") is a build error here. Remove the redundant
  PackageReference instead of suppressing it.
- xunit analyzers require passing `TestContext.Current.CancellationToken` to async calls in tests.
- Requiring BOTH credentials depends on each identity's `AuthenticationType` equalling its scheme
  name. JwtBearer sets this via `TokenValidationParameters.AuthenticationType` in `SecurityExtensions`.
- `ProblemDetailsAuthorizationResultHandler` makes a missing/invalid API key return 401 instead of the
  framework's default 403. Don't remove it. Authentication failures (401) always win over a missing scope (403).
- Integration tests use the `Testing` environment (no user-secrets, no appsettings.Development.json)
  and replace OIDC discovery with a static `OpenIdConnectConfiguration` holding a test RSA key. Keep
  JWT validation real; don't stub the auth handler.
- Read config lazily (options / resolve-time factories). Don't read config values while registering services:
  `WebApplicationFactory` overrides aren't visible yet, so the app would silently use the wrong settings
  (e.g. the wrong database) in tests. That's why connection strings are resolved inside the
  `DatabaseOptions` configure callback, not in `AddPersistence` itself.
- Shell snippets in docs must work in zsh (the macOS default): zsh doesn't word-split unquoted expansions,
  so build optional curl args with an array (see `get_token` in README).

## Security

- Never commit or log real API keys. Use user-secrets locally and `fly secrets` in production.
- Secrets in `keycloak/bellhop-realm.json` and `http/items.http` are local-dev-only by design.
- API keys are compared via SHA-256 + `CryptographicOperations.FixedTimeEquals`. Keep comparisons constant-time.
- Production Postgres: separate migrator and runtime roles, and `SSL Mode=VerifyFull`. Never give the
  runtime role ownership of the schema.
