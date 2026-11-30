# CLAUDE.md

ASP.NET Core resource-server API on .NET 11. Setup, running, deployment and the Postgres swap are
covered in README.md; this file holds the rules and pitfalls that aren't obvious from the code.

## Commands

- Build: `dotnet build` (warnings are errors)
- Test: `dotnet test` (no Keycloak or Docker needed)
- Run: `docker compose up -d` then `dotnet run --project src/Api` (http://localhost:5080). Requires the
  `ApiKey:Key` user-secret, or the API refuses to start.

## Architecture rules

- Dependencies: `Api → Application ← Infrastructure`; `Api → Infrastructure` only for `AddPersistence()`.
- Application has zero package dependencies. Keep it that way.
- No MediatR, AutoMapper, CQRS or generic repository. Use cases are plain classes (`CreateItemUseCase`).
- Validation lives in Application (`CreateItemValidator`), not in the Api. Error keys are camelCase JSON names.
- Storage is chosen by `Storage:Provider` in `src/Infrastructure/DependencyInjection.cs`. A new
  provider must not require changes to Api endpoints or Application.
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
- Options read config lazily (`Bind(section)`). Don't read config values eagerly in `Program.cs`, or
  test overrides stop applying.

## Security

- Never commit or log real API keys. Use user-secrets locally and `fly secrets` in production.
- Secrets in `keycloak/bellhop-realm.json` and `http/items.http` are local-dev-only by design.
- API keys are compared via SHA-256 + `CryptographicOperations.FixedTimeEquals`. Keep comparisons constant-time.

## Deployment constraint

The JSON store is safe only within one process. Stay at `fly scale count 1` with the `/data`
volume until a Postgres provider replaces it.
