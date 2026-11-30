# Bellhop API

ASP.NET Core (.NET 11) resource-server API. `POST /api/v1/items` requires **both** an OAuth 2.0 bearer
access token with the `items.write` scope **and** an `X-Api-Key` header. Items are stored in PostgreSQL.

```
src/
  Api             HTTP endpoints, authentication/authorization, ProblemDetails, DI wiring, `migrate` command
  Application     Item model, CreateItemUseCase, validation, IItemRepository
  Infrastructure  PostgreSQL repository and schema migrations
tests/
  UnitTests        validation, use case, API-key validator
  IntegrationTests in-memory API with test signing keys, against a throwaway Postgres container
db/seed/           development seed data (not migrations)
```

Dependencies: `Api → Application ← Infrastructure`, and `Api → Infrastructure` only for `AddPersistence()`
and `MigrateDatabaseAsync()`.

## Prerequisites

- .NET 11 SDK (`dotnet --version` ≥ 11.0.100)
- PostgreSQL 17. Either a local install such as [Postgres.app](https://postgresapp.com) on port 5432,
  or the Postgres container from `docker-compose.yml` on port 5433. **The API won't start without it.**
- Docker, which is used for:
  - local Keycloak;
  - the integration tests, which start a throwaway Postgres container;
  - optionally, the local Postgres.

## Quick start

First time only: set up a database ([Database → Local setup](#local-setup-with-postgresapp)). Then:

```sh
make up
```

That one command:
1. Checks .NET 11 and Docker, and starts Docker Desktop if it isn't running.
2. Generates an API key in user-secrets if you don't have one.
3. Reads the `ConnectionStrings:Bellhop` user-secret. If it points at port 5433, it starts the Docker
   Postgres; otherwise it checks that your local Postgres is reachable. If the secret isn't set, it
   stops and tells you how to set it.
4. Starts Keycloak and waits until it's ready.
5. Builds the API and starts it in the background on http://localhost:5080. Migrations run on startup.
6. Seeds the database with sample items.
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
| `make seed` | Re-apply the seed data |
| `make token` | Print a writer access token for curl: `curl -H "Authorization: Bearer $(make -s token)" …` |
| `make test` | Run all tests |
| `make clean` | `down`, then delete `.run/` (database untouched) |

The logic lives in `scripts/dev.sh`, which works with macOS's default bash 3.2.

The sections below explain each piece, and how to do everything by hand.

## Setup

1. **Set up the database.** See [Database](#database).
2. **Set a local API key.** (`make up` does this for you.) user-secrets stores it outside the repo, in `~/.microsoft/usersecrets/bellhop-api-local-dev/`:
   ```sh
   dotnet user-secrets set ApiKey:Key "$(openssl rand -base64 32)" --project src/Api
   dotnet user-secrets list --project src/Api        # copy the value for your requests
   export BELLHOP_API_KEY='<that value>'             # used by the curl commands and http/items.http
   ```
   The API refuses to start if `ApiKey:Key` or the connection string is missing.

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

## Database

Items are stored in PostgreSQL through [Npgsql](https://www.npgsql.org) with parameterized SQL. No ORM.
The connection string comes from `ConnectionStrings:Bellhop`; the app stops at startup if it's missing.

### Local setup with Postgres.app

Use this for Postgres.app, or any local Postgres on port 5432. `psql` ships inside Postgres.app; it
isn't on your PATH by default.

```sh
PSQL=/Applications/Postgres.app/Contents/Versions/latest/bin/psql
PW=$(openssl rand -hex 24)

echo "CREATE ROLE bellhop LOGIN PASSWORD :'pw';" | $PSQL -d postgres -v pw="$PW"
$PSQL -d postgres -c "CREATE DATABASE bellhop OWNER bellhop;"

dotnet user-secrets set ConnectionStrings:Bellhop \
  "Host=localhost;Port=5432;Database=bellhop;Username=bellhop;Password=$PW" --project src/Api
unset PW
```

Postgres.app shows a macOS permission prompt the first time a new app connects without a password.
Using a role with a password avoids that.

### Local setup with Docker instead

```sh
docker compose --profile postgres up -d     # Postgres 17 on localhost:5433 (not 5432, to avoid clashes)

dotnet user-secrets set ConnectionStrings:Bellhop \
  "Host=localhost;Port=5433;Database=bellhop;Username=bellhop;Password=local-dev-only-postgres-password" --project src/Api
```

`make up` starts this container for you whenever the connection string uses port 5433.

### Schema migrations

- **Where they live:** `src/Infrastructure/Persistence/Postgres/Migrations/NNNN_description.sql`,
  embedded in the assembly.
- **How they run:**
  - A small built-in migrator applies them in file-name order, each in its own transaction.
  - Applied migrations are recorded in `schema_migrations`.
  - A Postgres advisory lock makes concurrent runs safe.
- **When they run:**
  - **Development:** on startup (`Database:ApplyMigrationsOnStartup=true` in `appsettings.Development.json`).
  - **Production:** through the migrate command, which Fly runs as its `release_command` before each
    deploy:
    ```sh
    dotnet Bellhop.Api.dll migrate
    ```
    It applies pending migrations and exits without serving HTTP. It connects with
    `ConnectionStrings:BellhopMigrator` when that's set, and otherwise with `ConnectionStrings:Bellhop`.
    Startup migrations are off outside Development.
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

### Seed data (development only)

`db/seed/dev-items.sql` inserts 32 sample items. It's idempotent, so running it twice adds nothing.
`make up` applies it. By hand, start the API once first so the migration creates the table, then:

```sh
# Postgres.app
/Applications/Postgres.app/Contents/Versions/latest/bin/psql -d bellhop -f db/seed/dev-items.sql

# Docker
docker compose exec -T postgres psql -U bellhop -d bellhop < db/seed/dev-items.sql
```

Check: `$PSQL -d bellhop -c "select count(*) from items;"`

The seed is not a migration and never runs automatically in production.

### Resetting the local database

```sh
$PSQL -d postgres -c "DROP DATABASE bellhop;" -c "CREATE DATABASE bellhop OWNER bellhop;"
```

With Docker, run `docker compose --profile postgres down -v` instead.

## Testing

```sh
dotnet test
```

**Docker must be running for all integration tests.** They use [Testcontainers](https://dotnet.testcontainers.org)
to start one disposable `postgres:17-alpine` container per test run, and each test class gets its own
empty database in it. They never touch your local Postgres.

What's covered:

- **Unit tests:** validation, the create-item use case, and the API-key validator.
- **Endpoint tests:**
  - 201 (and the row in Postgres), 400, both 401 cases and 403; rejected requests store nothing.
  - Invalid tokens: untrusted signing key, expired, wrong audience, wrong issuer.
  - These run against the real API, with OIDC discovery replaced by a static configuration holding a
    test RSA key. The real JwtBearer handler still validates every token.
- **Repository tests:** migrator idempotency and concurrency, field round-trip, max lengths, duplicate
  ids, concurrent inserts.
- **Startup and migrations:** a missing connection string stops the app; startup migrations run only
  when enabled; the migrate command prefers the migrator connection string.

The test projects use xunit.v3 on Microsoft.Testing.Platform (enabled in `global.json`).

## Manual testing

End-to-end check against the real Keycloak. Requires Docker
([Docker Desktop](https://docs.docker.com/desktop/setup/install/mac-install/), OrbStack or Colima),
a configured database ([Database](#database)) and the API key from [Setup](#setup).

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
5. Check the stored data: `$PSQL -d bellhop -c "select * from items order by created_at_utc desc limit 5;"`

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

Checks that the image builds, runs as the non-root user, and that the migrate command works. Uses the
Docker Postgres on port 5433 (`docker compose --profile postgres up -d`):

```sh
docker build -t bellhop .
CS="Host=host.docker.internal;Port=5433;Database=bellhop;Username=bellhop;Password=local-dev-only-postgres-password"

docker run --rm -e ConnectionStrings__Bellhop="$CS" -e ApiKey__Key=test \
  -e Authentication__JwtBearer__Authority=https://example.com \
  bellhop dotnet /app/Bellhop.Api.dll migrate         # applies migrations and exits

docker run --rm -p 8081:8080 -e ConnectionStrings__Bellhop="$CS" -e ApiKey__Key=test \
  -e Authentication__JwtBearer__Authority=https://example.com bellhop
curl http://localhost:8081/healthz                    # expect "Healthy"
```

### Troubleshooting

- **`make up` says `ConnectionStrings:Bellhop` isn't set:** follow [Database](#database) once.
- **Token request fails:** Keycloak may still be starting; retry after a few seconds. If it keeps failing,
  check `docker compose logs keycloak` for realm-import errors.
- **Every request returns 401:** the API console logs the reason (Information level in Development).
  Request tokens from `http://localhost:8080`, not `127.0.0.1`, or the issuer won't match.
- **The writer's valid request returns 403:** the token has no `items.write` scope. Decode it at
  [jwt.io](https://jwt.io) (local tokens only) and check `scope`. Make sure the token request sent
  `scope=items.write`.
- **API won't start:** check the connection string (`dotnet user-secrets list --project src/Api`)
  and that Postgres is running. Postgres.app: elephant icon in the menu bar. Docker: `docker compose ps`.
- **`dotnet test` fails at startup:** Docker isn't running (`docker info`).
- **Reset:**
  - `docker compose down` stops Keycloak.
  - For the database, see [Resetting the local database](#resetting-the-local-database).

## Configuration

| Key (env var form) | Purpose |
|---|---|
| `Authentication__JwtBearer__Authority` | OIDC issuer URL (discovery + issuer validation) |
| `Authentication__JwtBearer__Audience` | Required `aud` (default `bellhop-api`) |
| `Authentication__JwtBearer__RequireHttpsMetadata` | `true` except local dev |
| `ApiKey__Key` | The API key (**secret**) |
| `ConnectionStrings__Bellhop` | Runtime Postgres connection string (**secret**, required) |
| `ConnectionStrings__BellhopMigrator` | Connection string for the migrate command (**secret**, optional; falls back to `Bellhop`) |
| `Database__ConnectionStringName` | Which connection string the app uses (default `Bellhop`) |
| `Database__MigrationConnectionStringName` | Which connection string the migrate command uses (default `BellhopMigrator`) |
| `Database__ApplyMigrationsOnStartup` | Run migrations at startup (`true` in Development, else `false`) |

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

Requires [`flyctl`](https://fly.io/docs/flyctl/install/) and a Fly account. `fly deploy` builds the
`Dockerfile` on Fly's remote builder, so you don't need Docker for this. `fly.toml` targets Singapore
(`primary_region = "sin"`).

1. **Choose a production identity provider.** The local Keycloak is not reachable from Fly. Use a
   hosted provider (Entra ID, Auth0, Keycloak running somewhere public over HTTPS, …) and
   register an API/audience and an `items.write` scope there.
2. **Create the app.** Edit `app` in `fly.toml`, then:
   ```sh
   fly apps create <your-app-name>
   ```
3. **Create a managed Postgres in Singapore with point-in-time recovery.** Use Fly Managed Postgres
   if it's offered in `sin` (check the dashboard; availability changes), or another managed Postgres in
   Singapore. Confirm that point-in-time recovery is on and how long backups are kept, and test a
   restore before storing real data.
4. **Create two roles.** The migrator owns the schema; the app's runtime role can only use the table:
   ```sql
   -- as the database admin, in the bellhop database
   CREATE ROLE bellhop_migrator LOGIN PASSWORD '<strong password>';
   CREATE ROLE bellhop_app      LOGIN PASSWORD '<strong password>';
   REVOKE CREATE ON SCHEMA public FROM PUBLIC;
   GRANT USAGE, CREATE ON SCHEMA public TO bellhop_migrator;
   GRANT USAGE ON SCHEMA public TO bellhop_app;
   -- tables the migrator creates later are usable by the app (INSERT/SELECT only)
   ALTER DEFAULT PRIVILEGES FOR ROLE bellhop_migrator IN SCHEMA public
     GRANT SELECT, INSERT ON TABLES TO bellhop_app;
   ```
   If the migrator already created tables before this grant, also run
   `GRANT SELECT, INSERT ON ALL TABLES IN SCHEMA public TO bellhop_app;`.
5. **Set secrets.** They become environment variables and never live in the repo. Generate the API key
   into a variable first so you can store it in your password manager; `fly secrets` can't show it later:
   ```sh
   API_KEY=$(openssl rand -base64 32); echo "$API_KEY"   # save it in your password manager now
   fly secrets set \
     ApiKey__Key="$API_KEY" \
     Authentication__JwtBearer__Authority="https://<your-idp>/..." \
     Authentication__JwtBearer__Audience="<your-audience>" \
     ConnectionStrings__Bellhop="Host=<host>;Database=bellhop;Username=bellhop_app;Password=<pw>;SSL Mode=VerifyFull" \
     ConnectionStrings__BellhopMigrator="Host=<host>;Database=bellhop;Username=bellhop_migrator;Password=<pw>;SSL Mode=VerifyFull"
   unset API_KEY
   ```
   `SSL Mode=VerifyFull` checks the server certificate and host name. If your provider uses its own CA,
   add `Root Certificate=<path>` and include that CA file in the image.
6. **Deploy:**
   ```sh
   fly deploy
   curl https://<your-app-name>.fly.dev/healthz
   ```
   Before switching to the new release, Fly runs `release_command` (`dotnet /app/Bellhop.Api.dll
   migrate`) in a temporary machine. If a migration fails, the deploy stops and the old release keeps
   running.

How it fits together:

- **HTTPS:** Fly terminates TLS (`force_https`). `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` makes the
  app see the original scheme and client IP.
- **State:** all data is in Postgres. Machines are stateless and run as the image's non-root user, so
  you can run more than one (`fly scale count 2`).
- **Health:** Fly polls `GET /healthz`, which needs no authentication.
- **Idle shutdown:** machines stop when idle and start on the next request (`auto_stop_machines`).

## Adding another storage provider

`IItemRepository` lives in Application, so `Api` endpoints and `Application` stay untouched:

1. Implement `IItemRepository` under `src/Infrastructure/Persistence/<Provider>/`.
2. In `src/Infrastructure/DependencyInjection.cs`, register it as `IItemRepository` (replacing
   `PostgresItemRepository`) together with its options and any startup work.
3. Add its configuration and connection settings.
