# Bellhop API

ASP.NET Core (.NET 11) resource-server API. `POST /api/v1/items` requires **both** an OAuth 2.0 bearer
access token with the `items.write` scope **and** an `X-Api-Key` header.

```
src/
  Api             HTTP endpoints, authentication/authorization, ProblemDetails, DI wiring
  Application     Item model, CreateItemUseCase, validation, IItemRepository
  Infrastructure  JSON-file repository (Postgres later)
tests/
  UnitTests        validation, use case, API-key validator
  IntegrationTests in-memory API with test signing keys + temp JSON file; repository tests
```

Dependencies: `Api → Application ← Infrastructure`, and `Api → Infrastructure` for `AddPersistence()` only.

## Prerequisites

- .NET 11 SDK (`dotnet --version` ≥ 11.0.100)
- Docker (only to run Keycloak locally — tests don't need it)

## Setup

Set a local API key with user-secrets (stored outside the repo, in `~/.microsoft/usersecrets/bellhop-api-local-dev/`):

```sh
dotnet user-secrets set ApiKey:Key "$(openssl rand -base64 32)" --project src/Api
dotnet user-secrets list --project src/Api        # copy the value for your requests
export BELLHOP_API_KEY='<that value>'             # used by the curl commands and http/items.http
```

The API refuses to start if `ApiKey:Key` is missing.

## Running locally

```sh
docker compose up -d                 # Keycloak on http://localhost:8080 (admin/admin, local only)
dotnet run --project src/Api         # API on http://localhost:5080
```

Keycloak auto-imports `keycloak/bellhop-realm.json`, which contains:

| Client | Secret (local dev only) | Can get `items.write`? |
|---|---|---|
| `bellhop-writer` | `local-dev-only-writer-secret` | yes, request `scope=items.write` |
| `bellhop-reader` | `local-dev-only-reader-secret` | no → demonstrates 403 |

Both clients get `aud: bellhop-api` from an audience mapper. These secrets are committed on purpose
and only work against the throwaway local Keycloak container.

### Calling the endpoint

Use `http/items.http` (VS Code REST Client, Rider, Visual Studio), or curl:

```sh
TOKEN=$(curl -s http://localhost:8080/realms/bellhop/protocol/openid-connect/token \
  -d grant_type=client_credentials \
  -d client_id=bellhop-writer \
  -d client_secret=local-dev-only-writer-secret \
  -d scope=items.write | sed -E 's/.*"access_token":"([^"]+)".*/\1/')

curl -i http://localhost:5080/api/v1/items \
  -H "Authorization: Bearer $TOKEN" \
  -H "X-Api-Key: $BELLHOP_API_KEY" \
  -H "Content-Type: application/json" \
  -d '{"name":"Luggage cart","description":"Brass, four wheels"}'
```

| Situation | Status |
|---|---|
| Valid token with `items.write` + valid API key + valid body | `201 Created` (no `Location` header) |
| Body fails validation (name missing/blank/>100, description >500) | `400` ValidationProblem |
| Token missing, malformed, wrong signature/issuer/audience, expired | `401` + `WWW-Authenticate: Bearer` |
| API key missing or wrong | `401` |
| Valid token + key, but no `items.write` scope | `403` + `WWW-Authenticate: Bearer error="insufficient_scope"` |

Authentication is checked before authorization, so a request with a bad key *and* a missing scope gets 401.
All errors are `application/problem+json`. Items are stored in `src/Api/data/items.json`
(created on startup; gitignored).

## Testing

```sh
dotnet test
```

No Keycloak needed. Integration tests host the real API with `WebApplicationFactory`, replace OIDC
discovery with a static configuration containing a test RSA key, and mint tokens with it. The
real JwtBearer handler still validates signature, issuer, audience and lifetime; tests cover an untrusted
key, an expired token, the wrong audience and the wrong issuer. Each test class uses its own temporary JSON file.

The test projects use xunit.v3 on Microsoft.Testing.Platform (enabled in `global.json`).

## Manual testing

End-to-end check against the real Keycloak. Requires Docker
([Docker Desktop](https://docs.docker.com/desktop/setup/install/mac-install/), OrbStack or Colima)
and the API key from [Setup](#setup).

1. Start Keycloak and wait until it's ready (about 20–30 s):
   ```sh
   docker compose up -d
   docker compose logs -f keycloak    # wait for "Listening on: http://0.0.0.0:8080", then Ctrl+C
   ```
2. Start the API in its own terminal: `dotnet run --project src/Api`
3. In another terminal, get one token with the scope and one without:
   ```sh
   export BELLHOP_API_KEY='<value from: dotnet user-secrets list --project src/Api>'

   get_token() {
     curl -s http://localhost:8080/realms/bellhop/protocol/openid-connect/token \
       -d grant_type=client_credentials -d client_id="$1" -d client_secret="$2" ${3:+-d scope=$3} \
     | sed -E 's/.*"access_token":"([^"]+)".*/\1/'
   }
   WRITER=$(get_token bellhop-writer local-dev-only-writer-secret items.write)
   READER=$(get_token bellhop-reader local-dev-only-reader-secret)
   echo "${WRITER:0:20}…"   # should start with "eyJ"
   ```
4. Exercise each case:
   ```sh
   # 201 Created
   curl -i http://localhost:5080/api/v1/items -H "Authorization: Bearer $WRITER" \
     -H "X-Api-Key: $BELLHOP_API_KEY" -H "Content-Type: application/json" \
     -d '{"name":"Luggage cart","description":"Brass"}'

   # 400 validation failure (no name)
   curl -i http://localhost:5080/api/v1/items -H "Authorization: Bearer $WRITER" \
     -H "X-Api-Key: $BELLHOP_API_KEY" -H "Content-Type: application/json" -d '{"description":"x"}'

   # 401 missing token
   curl -i http://localhost:5080/api/v1/items \
     -H "X-Api-Key: $BELLHOP_API_KEY" -H "Content-Type: application/json" -d '{"name":"x"}'

   # 401 wrong API key
   curl -i http://localhost:5080/api/v1/items -H "Authorization: Bearer $WRITER" \
     -H "X-Api-Key: wrong" -H "Content-Type: application/json" -d '{"name":"x"}'

   # 403 valid token without items.write
   curl -i http://localhost:5080/api/v1/items -H "Authorization: Bearer $READER" \
     -H "X-Api-Key: $BELLHOP_API_KEY" -H "Content-Type: application/json" -d '{"name":"x"}'
   ```
5. Check the stored data: `cat src/Api/data/items.json`

Tokens expire after 5 minutes; rerun step 3 if you start getting 401s.

### Testing the production image

Checks the Dockerfile and the entrypoint that gives the volume to the non-root user:

```sh
docker build -t bellhop .
docker volume create bellhop_data
docker run --rm -p 8081:8080 -v bellhop_data:/data \
  -e ApiKey__Key=test -e Authentication__JwtBearer__Authority=https://example.com \
  bellhop
curl http://localhost:8081/healthz      # expect "Healthy"
```

The JSON file is created at startup, so a volume permission problem makes the container exit right away.

### Troubleshooting

- **Token request fails:** Keycloak may still be starting; retry after a few seconds. If it keeps failing,
  check `docker compose logs keycloak` for realm-import errors.
- **Every request returns 401:** the API console logs the reason (Information level in Development).
  Request tokens from `http://localhost:8080`, not `127.0.0.1`, or the issuer won't match.
- **Reset:** `docker compose down` stops Keycloak; `rm -rf src/Api/data` clears stored items.

## Configuration

| Key (env var form) | Purpose |
|---|---|
| `Authentication__JwtBearer__Authority` | OIDC issuer URL (discovery + issuer validation) |
| `Authentication__JwtBearer__Audience` | Required `aud` (default `bellhop-api`) |
| `Authentication__JwtBearer__RequireHttpsMetadata` | `true` except local dev |
| `ApiKey__Key` | The API key (**secret**) |
| `Storage__Provider` | `JsonFile` (default) |
| `Storage__JsonFile__FilePath` | Absolute or content-root-relative path |

### Switching identity provider

Change only `Authority` and `Audience`. Signing keys and issuer come from the provider's discovery
document. The scope check accepts both `scope` (Keycloak, Auth0) and `scp` (Microsoft Entra ID).

| Provider | Authority | Audience |
|---|---|---|
| Keycloak | `https://<host>/realms/<realm>` | value of your audience mapper |
| Entra ID | `https://login.microsoftonline.com/<tenant-id>/v2.0` | the API's Application ID URI or client ID |
| Auth0 | `https://<tenant>.auth0.com/` | the API identifier |

## JSON store guarantees and limits

- Writes are serialized with a semaphore, so concurrent requests are safe **within one process**.
- Each write goes to a temp file in the same directory, is flushed to disk, then atomically renamed over
  the target. A crash or error mid-write leaves the previous file intact.
- A corrupt file is never overwritten; writes fail with an error instead.
- **Not safe across multiple instances.** Run exactly one instance until you move to Postgres.

## Deploy to Fly.io

Requires [`flyctl`](https://fly.io/docs/flyctl/install/) and a Fly account. `fly deploy` builds the
`Dockerfile` on Fly's remote builder, so you don't need Docker for this.

1. **Choose a production identity provider.** The local Keycloak is not reachable from Fly. Use a
   hosted provider (Entra ID, Auth0, Keycloak running somewhere public over HTTPS, …) and
   register an API/audience and an `items.write` scope there.
2. **Create the app.** Edit `app` (and optionally `primary_region`) in `fly.toml`, then:
   ```sh
   fly apps create <your-app-name>
   ```
3. **Create the volume.** It must be in the same region as the machine:
   ```sh
   fly volumes create bellhop_data --size 1 --region iad
   ```
4. **Set secrets.** They become environment variables and never live in the repo:
   ```sh
   fly secrets set \
     ApiKey__Key="$(openssl rand -base64 32)" \
     Authentication__JwtBearer__Authority="https://<your-idp>/..." \
     Authentication__JwtBearer__Audience="<your-audience>"
   ```
   Record the API key somewhere safe (e.g. a password manager). `fly secrets` can't show it to you later.
5. **Deploy and pin to one machine.** The JSON store is single-instance and a volume belongs to one machine:
   ```sh
   fly deploy
   fly scale count 1
   curl https://<your-app-name>.fly.dev/healthz
   ```

How it fits together:

- **HTTPS:** Fly terminates TLS (`force_https`). `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` makes the
  app see the original scheme and client IP.
- **Persistence:** `/data` is the Fly volume, and items live at `/data/items.json`. The entrypoint gives
  the volume to the non-root `app` user, then drops privileges before starting the API.
- **Health:** Fly polls `GET /healthz`, which needs no authentication.
- **Idle shutdown:** machines stop when idle and start on the next request (`auto_stop_machines`).
  Data survives because it's on the volume.
- **Backups:** Fly snapshots volumes daily. Treat a single volume as **not** highly available.

## Swapping to Postgres

Only Infrastructure and configuration change. `Api` endpoints and `Application` stay untouched.

1. Add the driver to Infrastructure:
   - In `Directory.Packages.props`: `<PackageVersion Include="Npgsql" Version="…" />`
   - In `Bellhop.Infrastructure.csproj`: `<PackageReference Include="Npgsql" />`
2. Implement `Infrastructure/Persistence/Postgres/PostgresItemRepository.cs : IItemRepository`, using
   `NpgsqlDataSource` and parameterized `INSERT INTO items (id, name, description, created_at_utc) …`.
   Pass the `CancellationToken` through.
3. Add a schema script or migration. Suggested columns:
   - `id uuid primary key`
   - `name varchar(100) not null`
   - `description varchar(500) null`
   - `created_at_utc timestamptz not null`
4. Register it in `Infrastructure/DependencyInjection.cs`:
   ```csharp
   "Postgres" => services.AddPostgresStorage(configuration),
   ```
   Make `AddPostgresStorage` register `NpgsqlDataSource` from `ConnectionStrings:Bellhop` and
   `IItemRepository → PostgresItemRepository`.
5. Configure:
   - Set `Storage__Provider=Postgres` and `ConnectionStrings__Bellhop=…`. On Fly, set the connection
     string with `fly secrets set` and attach Fly Managed Postgres.
   - Remove the `[[mounts]]` block from `fly.toml`.
   - You can now `fly scale count 2+`.
6. Add repository integration tests against a disposable Postgres, e.g. a `postgres` service in
   `docker-compose.yml`.

IDs are already UUIDv7 (time-ordered), which index well as a Postgres primary key.
