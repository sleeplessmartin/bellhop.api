# Bellhop API

ASP.NET Core (.NET 11) resource-server API. `POST /api/v1/items` requires **both** an OAuth 2.0 bearer
access token with the `items.write` scope **and** an `X-Api-Key` header. Items are stored in a JSON file
(default) or PostgreSQL, chosen by configuration.

```
src/
  Api             HTTP endpoints, authentication/authorization, ProblemDetails, DI wiring
  Application     Item model, CreateItemUseCase, validation, IItemRepository
  Infrastructure  storage providers: JSON file, PostgreSQL (+ schema migrations)
tests/
  UnitTests        validation, use case, API-key validator
  IntegrationTests in-memory API with test signing keys; JSON and Postgres repositories
db/seed/           development seed data (not migrations)
```

Dependencies: `Api → Application ← Infrastructure`, and `Api → Infrastructure` for `AddPersistence()` only.

## Prerequisites

- .NET 11 SDK (`dotnet --version` ≥ 11.0.100)
- Docker, which is used for:
  - local Keycloak;
  - the Postgres integration tests, which start a throwaway container;
  - optionally, a local Postgres.
- Optional: a local PostgreSQL 17 such as [Postgres.app](https://postgresapp.com). Without one, use the
  Postgres container from `docker-compose.yml`.

## Quick start

```sh
make up
```

That one command:
1. Checks .NET 11 and Docker, and starts Docker Desktop if it isn't running.
2. Generates an API key in user-secrets if you don't have one.
3. Starts Keycloak and waits until it's ready.
4. Prepares storage: JSON file by default. If you've opted into Postgres (see [Storage](#storage)),
   it checks that Postgres is reachable, or starts the Docker Postgres on port 5433.
5. Builds the API and starts it in the background on http://localhost:5080.
6. Seeds Postgres with sample items (skipped for JSON storage).
7. Writes `.run/bellhop-local.postman_environment.json` containing your API key. This file is gitignored.

**Postman, first time only:** import `postman/bellhop.postman_collection.json` and
`.run/bellhop-local.postman_environment.json`, then select the **Bellhop Local** environment. Open
**1. Create item (201)** and click **Send**. The collection fetches access tokens from Keycloak
automatically, and each request has tests that check the expected status.

After that, each time you only need `make up` and then **Send**.

| Command | What it does |
|---|---|
| `make up` | Set up and start everything (safe to re-run; restarts the API with your latest code) |
| `make down` | Stop the API and Docker services (data is kept) |
| `make restart` | Rebuild and restart the API only |
| `make status` | Show what's running |
| `make logs` | Follow the API log (`.run/api.log`) |
| `make seed` | Re-apply the Postgres seed data |
| `make token` | Print a writer access token for curl: `curl -H "Authorization: Bearer $(make -s token)" …` |
| `make test` | Run all tests |
| `make clean` | `down`, then delete `.run/` and local JSON data (Postgres data untouched) |

The logic lives in `scripts/dev.sh`, which works with macOS's default bash 3.2.

The sections below explain each piece, and how to do everything by hand.

## Setup

1. **Set a local API key.** (`make up` does this for you.) user-secrets stores it outside the repo, in `~/.microsoft/usersecrets/bellhop-api-local-dev/`:
   ```sh
   dotnet user-secrets set ApiKey:Key "$(openssl rand -base64 32)" --project src/Api
   dotnet user-secrets list --project src/Api        # copy the value for your requests
   export BELLHOP_API_KEY='<that value>'             # used by the curl commands and http/items.http
   ```
   The API refuses to start if `ApiKey:Key` is missing.

2. **Choose storage.** The default is the JSON file, so you can skip this step. To use Postgres, see [Storage](#storage).

## Running locally

```sh
docker compose up -d                 # Keycloak on http://localhost:8080 (admin/admin, local only)
dotnet run --project src/Api         # API on http://localhost:5080
```

The startup log shows which storage is in use, e.g. `Using storage provider Postgres.`

Keycloak auto-imports `keycloak/bellhop-realm.json`, which contains:

| Client | Secret (local dev only) | Can get `items.write`? |
|---|---|---|
| `bellhop-writer` | `local-dev-only-writer-secret` | yes, request `scope=items.write` |
| `bellhop-reader` | `local-dev-only-reader-secret` | no → demonstrates 403 |

Both clients get `aud: bellhop-api` from an audience mapper. These secrets are committed on purpose
and only work against the throwaway local Keycloak container.

### Calling the endpoint

Use `http/items.http` (VS Code REST Client, Rider, Visual Studio), Postman (see
[Using Postman](#using-postman)), or curl:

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
All errors are `application/problem+json`.

## Storage

`Storage:Provider` selects the implementation of `IItemRepository`:

| Provider | When | Data location |
|---|---|---|
| `JsonFile` (default) | Zero setup; single instance only | `Storage:JsonFile:FilePath` (default `src/Api/data/items.json`, gitignored) |
| `Postgres` | Opt-in locally; needed for more than one instance | `ConnectionStrings:Bellhop` |

### JSON file

- Writes are serialized with a semaphore, so concurrent requests are safe **within one process**.
- Each write goes to a temp file in the same directory, is flushed to disk, then atomically renamed over
  the target. A crash or error mid-write leaves the previous file intact.
- A corrupt file is never overwritten; writes fail with an error instead.
- The file is created at startup if missing.
- **Not safe across multiple instances.**

### PostgreSQL

The repository uses [Npgsql](https://www.npgsql.org) with parameterized SQL. No ORM.

#### Local setup with Postgres.app (or any local Postgres on port 5432)

`psql` ships inside Postgres.app; it isn't on your PATH by default.

```sh
PSQL=/Applications/Postgres.app/Contents/Versions/latest/bin/psql
PW=$(openssl rand -hex 24)

echo "CREATE ROLE bellhop LOGIN PASSWORD :'pw';" | $PSQL -d postgres -v pw="$PW"
$PSQL -d postgres -c "CREATE DATABASE bellhop OWNER bellhop;"

dotnet user-secrets set ConnectionStrings:Bellhop \
  "Host=localhost;Port=5432;Database=bellhop;Username=bellhop;Password=$PW" --project src/Api
dotnet user-secrets set Storage:Provider Postgres --project src/Api
unset PW
```

Postgres.app shows a macOS permission prompt the first time a new app connects without a password.
Using a role with a password avoids that.

#### Local setup with Docker instead

```sh
docker compose --profile postgres up -d     # Postgres 17 on localhost:5433 (not 5432, to avoid clashes)

dotnet user-secrets set ConnectionStrings:Bellhop \
  "Host=localhost;Port=5433;Database=bellhop;Username=bellhop;Password=local-dev-only-postgres-password" --project src/Api
dotnet user-secrets set Storage:Provider Postgres --project src/Api
```

#### Opting in and out

Postgres is **opt-in in Development** through the `Storage:Provider` user-secret.
`appsettings*.json` keep `JsonFile` as the default. To switch back:

```sh
dotnet user-secrets remove Storage:Provider --project src/Api
```

#### Schema migrations

- **Where they live:** `src/Infrastructure/Persistence/Postgres/Migrations/NNNN_description.sql`,
  embedded in the assembly.
- **How they run:**
  - A small built-in migrator applies them in file-name order, each in its own transaction.
  - Applied migrations are recorded in `schema_migrations`.
  - A Postgres advisory lock makes concurrent startups safe.
- **When they run:**
  - In Development they run on startup (`Storage:Postgres:ApplyMigrationsOnStartup=true` in
    `appsettings.Development.json`).
  - Elsewhere they're off by default; set `Storage__Postgres__ApplyMigrationsOnStartup=true` to enable them.
- **To change the schema,** add a new file such as `0002_add_something.sql`. Never edit a migration
  that has already been applied.

Current schema:

```sql
CREATE TABLE items (
    id             uuid         PRIMARY KEY,         -- UUIDv7, time-ordered
    name           varchar(100) NOT NULL,
    description    varchar(500) NULL,
    created_at_utc timestamptz  NOT NULL
);
CREATE INDEX ix_items_created_at_utc ON items (created_at_utc);
```

#### Seed data (development only)

`db/seed/dev-items.sql` inserts 32 sample items. It's idempotent, so running it twice adds nothing.
Start the API once first so the migration creates the table, then:

```sh
# Postgres.app
/Applications/Postgres.app/Contents/Versions/latest/bin/psql -d bellhop -f db/seed/dev-items.sql

# Docker
docker compose exec -T postgres psql -U bellhop -d bellhop < db/seed/dev-items.sql
```

Check: `$PSQL -d bellhop -c "select count(*) from items;"`

The seed is not a migration and never runs automatically, so it can't reach production.

#### Resetting the local database

```sh
$PSQL -d postgres -c "DROP DATABASE bellhop;" -c "CREATE DATABASE bellhop OWNER bellhop;"
```

With Docker, run `docker compose --profile postgres down -v` instead.

## Testing

```sh
dotnet test
```

**Docker must be running.** The Postgres tests use [Testcontainers](https://dotnet.testcontainers.org)
to start a disposable `postgres:17-alpine` container. They never touch your local Postgres.

What's covered:

- **Unit tests:** validation, the create-item use case, and the API-key validator.
- **Endpoint tests (JSON storage):**
  - 201, 400, both 401 cases and 403.
  - Invalid tokens: untrusted signing key, expired, wrong audience, wrong issuer.
  - These run against the real API, with OIDC discovery replaced by a static configuration holding a
    test RSA key. The real JwtBearer handler still validates every token. Each test class uses its own
    temporary JSON file.
- **Endpoint test (Postgres storage):** the full API with `Storage:Provider=Postgres` and migrations
  applied on startup.
- **Repository tests:**
  - JSON: file creation, concurrent writes, corrupt-file protection, cancellation.
  - Postgres: migrator idempotency and concurrency, field round-trip, max lengths, duplicate ids,
    concurrent inserts.
- **Startup validation:** an unknown provider or a missing connection string stops the app.

The test projects use xunit.v3 on Microsoft.Testing.Platform (enabled in `global.json`).

## Manual testing

End-to-end check against the real Keycloak. Requires Docker
([Docker Desktop](https://docs.docker.com/desktop/setup/install/mac-install/), OrbStack or Colima)
and the API key from [Setup](#setup). Works with either storage provider.

1. Start Keycloak and wait until it's ready (about 15–30 s):
   ```sh
   docker compose up -d
   until curl -sf http://localhost:8080/realms/bellhop/.well-known/openid-configuration >/dev/null; do sleep 2; done
   ```
2. Start the API in its own terminal: `dotnet run --project src/Api`
3. In another terminal, get one token with the scope and one without. The helper works in zsh (the
   macOS default) and bash:
   ```sh
   export BELLHOP_API_KEY='<value from: dotnet user-secrets list --project src/Api>'

   get_token() {
     local extra=()
     if [ -n "${3:-}" ]; then extra=(-d "scope=$3"); fi
     curl -s http://localhost:8080/realms/bellhop/protocol/openid-connect/token \
       -d grant_type=client_credentials -d client_id="$1" -d client_secret="$2" "${extra[@]}" \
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
5. Check the stored data:
   - JSON: `cat src/Api/data/items.json`
   - Postgres: `$PSQL -d bellhop -c "select * from items order by created_at_utc desc limit 5;"`

Tokens expire after 5 minutes; rerun step 3 if you start getting 401s.

### Using Postman

The quickest way is the ready-made collection (see [Quick start](#quick-start)):

- **Requests:** `postman/bellhop.postman_collection.json` covers every case: 201, 400, three 401s,
  403, and the health check.
- **Tokens:** a collection-level pre-request script gets and caches the writer and reader tokens from
  Keycloak.
- **API key:** comes from the environment file `make up` generates. The committed collection never
  contains it.

To set up OAuth by hand instead, open a collection's **Authorization** and choose **OAuth 2.0**, then:

- Grant Type: **Client Credentials**
- Access Token URL: `http://localhost:8080/realms/bellhop/protocol/openid-connect/token`
- Client ID / Secret: `bellhop-writer` / `local-dev-only-writer-secret`
- Scope: `items.write`

Click **Get New Access Token**, then **Use Token**. On the request, add the header `X-Api-Key`. Put
the real key in a variable's *Current value* column, not *Initial value*, so Postman doesn't sync it.

For the 403 case, get a second token with `bellhop-reader` / `local-dev-only-reader-secret` and an empty Scope.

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
- **The writer's valid request returns 403:** the token has no `items.write` scope. Decode it at
  [jwt.io](https://jwt.io) (local tokens only) and check `scope`. Make sure the token request sent
  `scope=items.write`.
- **API won't start with Postgres:** check the connection string (`dotnet user-secrets list --project src/Api`)
  and that Postgres is running. Postgres.app: elephant icon in the menu bar. Docker: `docker compose ps`.
- **`dotnet test` fails in Postgres tests:** Docker isn't running (`docker info`).
- **Reset:**
  - `docker compose down` stops Keycloak.
  - `rm -rf src/Api/data` clears JSON items.
  - For Postgres, see [Resetting the local database](#resetting-the-local-database).

## Configuration

| Key (env var form) | Purpose |
|---|---|
| `Authentication__JwtBearer__Authority` | OIDC issuer URL (discovery + issuer validation) |
| `Authentication__JwtBearer__Audience` | Required `aud` (default `bellhop-api`) |
| `Authentication__JwtBearer__RequireHttpsMetadata` | `true` except local dev |
| `ApiKey__Key` | The API key (**secret**) |
| `Storage__Provider` | `JsonFile` (default) or `Postgres` |
| `Storage__JsonFile__FilePath` | Absolute or content-root-relative path |
| `ConnectionStrings__Bellhop` | Postgres connection string (**secret**) |
| `Storage__Postgres__ConnectionStringName` | Which connection string to use (default `Bellhop`) |
| `Storage__Postgres__ApplyMigrationsOnStartup` | Run migrations at startup (`true` in Development, else `false`) |

Invalid or missing required settings stop the app at startup with a message naming the setting.

### Switching identity provider

Change only `Authority` and `Audience`. Signing keys and issuer come from the provider's discovery
document. The scope check accepts both `scope` (Keycloak, Auth0) and `scp` (Microsoft Entra ID).

| Provider | Authority | Audience |
|---|---|---|
| Keycloak | `https://<host>/realms/<realm>` | value of your audience mapper |
| Entra ID | `https://login.microsoftonline.com/<tenant-id>/v2.0` | the API's Application ID URI or client ID |
| Auth0 | `https://<tenant>.auth0.com/` | the API identifier |

## Deploy to Fly.io

> The Fly configuration currently deploys with the **JSON file** provider on a volume. Moving production
> to Postgres is a separate, upcoming step (see [Moving Fly.io to Postgres](#moving-flyio-to-postgres)).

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

### Moving Fly.io to Postgres

The application side is done. The remaining infrastructure work:

1. Create a Fly Managed Postgres cluster and a `bellhop` database/user.
2. Set secrets:
   - `fly secrets set ConnectionStrings__Bellhop="Host=…;Database=bellhop;Username=…;Password=…;SSL Mode=Require"`
   - `fly secrets set Storage__Provider=Postgres`
3. Run migrations, using either:
   - `Storage__Postgres__ApplyMigrationsOnStartup=true` (the advisory lock makes this safe with several
     machines), or
   - a Fly `release_command`.
4. Remove the `[[mounts]]` block and the `Storage__…` JSON settings from `fly.toml`, delete the volume,
   then scale to 2 or more machines.

## Adding another storage provider

Only Infrastructure and configuration change; `Api` endpoints and `Application` stay untouched.

1. Implement `IItemRepository` under `src/Infrastructure/Persistence/<Provider>/`.
2. In `src/Infrastructure/Persistence/StorageOptions.cs`, add the name to `StorageProviders`.
3. In `src/Infrastructure/DependencyInjection.cs`:
   - register the implementation and its options;
   - add a case to the `IItemRepository` factory.
4. If the provider needs startup work (create file, migrate), add a case in `StorageInitializer`.
5. Configure `Storage:Provider` and the provider's settings.
