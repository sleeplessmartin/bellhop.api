#!/usr/bin/env bash
# Local development orchestration for the Bellhop API. Called by the Makefile.
# Works with macOS's default bash 3.2. Requires: .NET 11 SDK, Docker.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

API_PROJECT="src/Api"
API_URL="http://localhost:5080"
KEYCLOAK_URL="http://localhost:8080"
REALM_URL="$KEYCLOAK_URL/realms/bellhop"
RUN_DIR="$ROOT/.run"
PID_FILE="$RUN_DIR/api.pid"
LOG_FILE="$RUN_DIR/api.log"
POSTMAN_ENV="$RUN_DIR/bellhop-local.postman_environment.json"
POSTGRES_APP_PSQL="/Applications/Postgres.app/Contents/Versions/latest/bin/psql"

# ---------- output ----------
if [ -t 1 ]; then B=$'\033[1m'; G=$'\033[32m'; Y=$'\033[33m'; R=$'\033[31m'; C=$'\033[36m'; N=$'\033[0m'; else B=; G=; Y=; R=; C=; N=; fi
step() { printf '%s==>%s %s\n' "$C" "$N" "$*"; }
ok()   { printf '    %s✔%s %s\n' "$G" "$N" "$*"; }
warn() { printf '    %s!%s %s\n' "$Y" "$N" "$*"; }
die()  { printf '%s✖ %s%s\n' "$R" "$*" "$N" >&2; exit 1; }

# ---------- helpers ----------
secrets()      { dotnet user-secrets list --project "$API_PROJECT" 2>/dev/null || true; }
secret_get()   { secrets | sed -n "s/^$1 = //p" | head -1; }
cs_get()       { # cs_get "<connection string>" <key, lowercase>
  printf '%s' "$1" | tr ';' '\n' | awk -F= -v k="$2" '{ key=tolower($1); gsub(/^ +| +$/, "", key) } key==k { print substr($0, index($0, "=") + 1); exit }'
}
api_pid()      { [ -f "$PID_FILE" ] && kill -0 "$(cat "$PID_FILE")" 2>/dev/null && cat "$PID_FILE" || true; }
wait_for_url() { # wait_for_url <url> <seconds>
  local i=0; while [ "$i" -lt "$2" ]; do curl -sf -o /dev/null "$1" && return 0; sleep 1; i=$((i + 1)); done; return 1
}

check_prereqs() {
  step "Checking prerequisites"
  command -v dotnet >/dev/null || die ".NET SDK not found. Install the .NET 11 SDK: https://dotnet.microsoft.com/download"
  dotnet --list-sdks | grep -q '^11\.' || die ".NET 11 SDK not found (dotnet --list-sdks)."
  command -v docker >/dev/null || die "Docker not found. Install Docker Desktop, OrbStack or Colima."
  ok ".NET $(dotnet --version)"

  if ! docker info >/dev/null 2>&1; then
    if [ "$(uname)" = "Darwin" ] && [ -d /Applications/Docker.app ]; then
      warn "Docker isn't running; starting Docker Desktop…"
      open -a Docker
      local i=0; until docker info >/dev/null 2>&1; do
        i=$((i + 1)); [ "$i" -gt 90 ] && die "Docker didn't start within 90 s."
        sleep 1
      done
    else
      die "Docker isn't running. Start it and retry."
    fi
  fi
  ok "Docker $(docker info --format '{{.ServerVersion}}')"
}

ensure_api_key() {
  step "Checking API key (user-secrets)"
  if [ -n "$(secret_get 'ApiKey:Key')" ]; then
    ok "ApiKey:Key already set"
  else
    dotnet user-secrets set ApiKey:Key "$(openssl rand -hex 32)" --project "$API_PROJECT" >/dev/null
    ok "Generated a new ApiKey:Key"
  fi
}

start_keycloak() {
  step "Starting Keycloak"
  docker compose up -d keycloak >/dev/null 2>&1 || die "docker compose up failed (docker compose logs keycloak)."
  wait_for_url "$REALM_URL/.well-known/openid-configuration" 120 || die "Keycloak not ready after 120 s (docker compose logs keycloak)."
  ok "Keycloak ready at $KEYCLOAK_URL (admin / admin)"
}

# Sets PG_HOST PG_PORT PG_DB PG_USER PG_PASSWORD from the ConnectionStrings:Bellhop user-secret.
detect_database() {
  local cs; cs="$(secret_get 'ConnectionStrings:Bellhop')"
  if [ -z "$cs" ]; then
    die "ConnectionStrings:Bellhop isn't set. Configure Postgres first (README → Database):
    Postgres.app (port 5432): create the bellhop role and database, then set the user-secret.
    Docker (port 5433):       dotnet user-secrets set ConnectionStrings:Bellhop \\
      \"Host=localhost;Port=5433;Database=bellhop;Username=bellhop;Password=local-dev-only-postgres-password\" --project $API_PROJECT"
  fi
  PG_HOST="$(cs_get "$cs" host)"; PG_HOST="${PG_HOST:-localhost}"
  PG_PORT="$(cs_get "$cs" port)"; PG_PORT="${PG_PORT:-5432}"
  PG_DB="$(cs_get "$cs" database)"; PG_USER="$(cs_get "$cs" username)"; PG_PASSWORD="$(cs_get "$cs" password)"
}

start_database() {
  step "Preparing Postgres"
  detect_database

  if [ "$PG_PORT" = "5433" ]; then
    docker compose --profile postgres up -d --wait postgres >/dev/null 2>&1 || die "Couldn't start the Postgres container (docker compose logs postgres)."
    ok "Postgres container ready on localhost:5433"
  elif ! (exec 3<>"/dev/tcp/$PG_HOST/$PG_PORT") 2>/dev/null; then
    die "Nothing is listening on ${PG_HOST}:${PG_PORT}. Start Postgres (e.g. open Postgres.app) and retry."
  else
    ok "Postgres reachable on ${PG_HOST}:${PG_PORT} (database: $PG_DB)"
  fi
}

stop_api() {
  local pid; pid="$(api_pid)"
  if [ -n "$pid" ]; then
    kill "$pid" 2>/dev/null || true
    local i=0; while kill -0 "$pid" 2>/dev/null && [ "$i" -lt 20 ]; do sleep 0.5; i=$((i + 1)); done
    kill -9 "$pid" 2>/dev/null || true
  fi
  rm -f "$PID_FILE"
}

start_api() {
  step "Building and starting the API"
  stop_api
  if lsof -nP -iTCP:5080 -sTCP:LISTEN >/dev/null 2>&1; then
    die "Port 5080 is already in use by another process (lsof -iTCP:5080)."
  fi
  dotnet build "$API_PROJECT" -v quiet -nologo >/dev/null || die "Build failed (run: dotnet build $API_PROJECT)."

  mkdir -p "$RUN_DIR"
  # Run the built DLL directly (content root = src/Api). `exec` makes the background subshell *become*
  # the API process, so $! is the API's PID, and no stray shell keeps the caller's terminal/pipe open.
  (
    cd "$API_PROJECT"
    export ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS="$API_URL"
    exec nohup dotnet bin/Debug/net11.0/Bellhop.Api.dll >"$LOG_FILE" 2>&1 </dev/null
  ) &
  echo $! >"$PID_FILE"

  if ! wait_for_url "$API_URL/healthz" 60; then
    tail -n 30 "$LOG_FILE" >&2 || true
    stop_api
    die "API didn't become healthy. Log above (full log: $LOG_FILE)."
  fi
  ok "API running at $API_URL (pid $(cat "$PID_FILE"), log: make logs)"
}

run_psql() { # run_psql [psql args] < file   (uses PG_* from detect_database)
  if [ "$PG_PORT" = "5433" ]; then
    docker compose exec -T postgres psql -q -v ON_ERROR_STOP=1 -U "$PG_USER" -d "$PG_DB" "$@"
  else
    local psql_bin
    psql_bin="$(command -v psql || true)"; [ -n "$psql_bin" ] || psql_bin="$POSTGRES_APP_PSQL"
    [ -x "$psql_bin" ] || return 127
    PGPASSWORD="$PG_PASSWORD" "$psql_bin" -q -v ON_ERROR_STOP=1 -h "$PG_HOST" -p "$PG_PORT" -U "$PG_USER" -d "$PG_DB" "$@"
  fi
}

seed() {
  step "Seeding data"
  detect_database
  local rc=0
  run_psql <db/seed/dev-items.sql || rc=$?
  if [ "$rc" -eq 127 ]; then
    warn "psql not found; skipped seeding. Run it manually (README → Seed data)."
  elif [ "$rc" -ne 0 ]; then
    die "Seeding failed."
  else
    local count; count="$(echo 'SELECT count(*) FROM items;' | run_psql -At 2>/dev/null || echo '?')"
    ok "Seed applied (items in database: $(echo "$count" | tr -d '[:space:]'))"
  fi
}

write_postman_env() {
  step "Writing Postman environment"
  mkdir -p "$RUN_DIR"
  cat >"$POSTMAN_ENV" <<JSON
{
  "id": "6f1d1c3e-8b1a-4c55-9d0e-bellhop00local",
  "name": "Bellhop Local",
  "values": [
    { "key": "baseUrl", "value": "$API_URL", "type": "default", "enabled": true },
    { "key": "tokenUrl", "value": "$REALM_URL/protocol/openid-connect/token", "type": "default", "enabled": true },
    { "key": "apiKey", "value": "$(secret_get 'ApiKey:Key')", "type": "secret", "enabled": true }
  ],
  "_postman_variable_scope": "environment"
}
JSON
  ok "$POSTMAN_ENV"
}

summary() {
  cat <<TXT

${G}${B}✔ Bellhop is running${N}

  API        $API_URL
  Database   ${PG_HOST}:${PG_PORT}/${PG_DB}
  Keycloak   $KEYCLOAK_URL  (admin console: admin / admin)

${B}Postman — first time only:${N}
  1. Import  ${C}postman/bellhop.postman_collection.json${N}
  2. Import  ${C}.run/bellhop-local.postman_environment.json${N}  and select the "Bellhop Local" environment
  3. Open "1. Create item (201)" and click ${B}Send${N} — the access token is fetched automatically.

  Next time: ${C}make up${N}, then Send.  Stop: ${C}make down${N}.  Logs: ${C}make logs${N}.
TXT
}

token() {
  curl -sf "$REALM_URL/protocol/openid-connect/token" \
    -d grant_type=client_credentials -d client_id=bellhop-writer \
    -d client_secret=local-dev-only-writer-secret -d scope=items.write \
  | sed -E 's/.*"access_token":"([^"]+)".*/\1/' || die "Couldn't get a token. Is Keycloak running? (make up)"
}

status() {
  local pid; pid="$(api_pid)"
  if [ -n "$pid" ]; then ok "API running (pid $pid) at $API_URL"; else warn "API not running"; fi
  if [ -n "$(secret_get 'ConnectionStrings:Bellhop')" ]; then
    detect_database; ok "Database: ${PG_HOST}:${PG_PORT}/${PG_DB}"
  else
    warn "Database not configured (ConnectionStrings:Bellhop user-secret is missing)"
  fi
  docker compose ps --format '    {{.Service}}: {{.State}} ({{.Status}})' 2>/dev/null || warn "Docker not running"
}

case "${1:-}" in
  up)      check_prereqs; ensure_api_key; start_database; start_keycloak; start_api; seed; write_postman_env; summary ;;
  restart) start_api ;;
  down)    step "Stopping"; stop_api; ok "API stopped"; docker compose --profile postgres stop >/dev/null 2>&1 || true; ok "Docker services stopped (data kept)" ;;
  status)  status ;;
  logs)    [ -f "$LOG_FILE" ] || die "No log yet. Run: make up"; tail -n 50 -f "$LOG_FILE" ;;
  seed)    seed ;;
  token)   token ;;
  test)    check_prereqs; dotnet test ;;
  clean)   "$0" down; rm -rf "$RUN_DIR"; ok "Removed .run/ (Postgres data untouched)" ;;
  *)       die "Usage: $0 {up|down|restart|status|logs|seed|token|test|clean}" ;;
esac
