#!/usr/bin/env bash
# Starts the development stack: PostgreSQL in Docker, the migrations, the host on http://localhost:8000 (Development) and, when web/node_modules exists, the web project on
# http://localhost:5173. Idempotent: what already runs is kept. Everything it writes stays in this folder (.dev/) and in its own Docker container and volume.
set -euo pipefail
cd "$(dirname "$0")/.."
root="$PWD"
state="$root/.dev"
mkdir -p "$state"

db_port="${DB_PORT:-55432}"
container="octoclient-dev-db"
host_url="http://localhost:8000"
admin_id="11111111-1111-4111-8111-111111111111"
admin_email="admin@octoclient.local"

# The administrator's password for the web project's sign-in: made once, kept in .dev/admin-password (not committed), Development only.
if [[ ! -s "$state/admin-password" ]]; then
  (umask 077; openssl rand -hex 12 > "$state/admin-password")
fi
admin_password="$(cat "$state/admin-password")"

# 1. PostgreSQL.
if ! docker ps --format '{{.Names}}' | grep -qx "$container"; then
  if docker ps -a --format '{{.Names}}' | grep -qx "$container"; then
    docker start "$container" >/dev/null
  else
    docker run -d --name "$container" -e POSTGRES_PASSWORD=postgres -e POSTGRES_DB=app_dev \
      -p "127.0.0.1:${db_port}:5432" postgres:17-alpine >/dev/null
  fi
fi
for _ in $(seq 60); do docker exec "$container" pg_isready -U postgres -d app_dev >/dev/null 2>&1 && break; sleep 1; done
docker exec "$container" pg_isready -U postgres -d app_dev >/dev/null

# The host's environment: Development, the database above, the administrator (in Accounts:Administrators of appsettings.Development.json) and its login.
export ASPNETCORE_ENVIRONMENT=Development
export ASPNETCORE_URLS="$host_url"
export DB_PORT="$db_port"
export Accounts__Logins__0__Id="$admin_id"
export Accounts__Logins__0__Email="$admin_email"
export Accounts__Logins__0__Name="Administrator"
export Accounts__Logins__0__Password="$admin_password"

running() { [[ -f "$state/host.pid" ]] && kill -0 "$(cat "$state/host.pid")" 2>/dev/null; }

if ! running; then
  # 2. Build and apply the migrations (the host exits after them).
  dotnet build src/OctoClient.Host -nologo -v q -clp:NoSummary > "$state/build.log" 2>&1 || { cat "$state/build.log"; exit 1; }
  out="$root/src/OctoClient.Host/bin/Debug/net10.0"
  (cd "$out" && dotnet OctoClient.Host.dll --migrate) > "$state/migrate.log" 2>&1 || { cat "$state/migrate.log"; exit 1; }

  # 3. The host, in the background.
  (cd "$out" && nohup dotnet OctoClient.Host.dll < /dev/null > "$state/host.log" 2>&1 & echo $! > "$state/host.pid")
fi

for _ in $(seq 120); do curl -sf "$host_url/health/ready" >/dev/null 2>&1 && break; sleep 0.5; done
if ! curl -sf "$host_url/health/ready" >/dev/null 2>&1; then
  echo "dev/up.sh: the host did not become ready; the end of .dev/host.log:" >&2
  tail -n 40 "$state/host.log" >&2
  exit 1
fi

# 4. The web project (optional: only when its packages are installed), proxying /api to the host.
if [[ -d web/node_modules && "${NO_WEB:-}" != "1" ]]; then
  if ! { [[ -f "$state/web.pid" ]] && kill -0 "$(cat "$state/web.pid")" 2>/dev/null; }; then
    (cd web && EOLENT_API_URL="$host_url" nohup npx vite --port 5173 --strictPort < /dev/null > "$state/web.log" 2>&1 & echo $! > "$state/web.pid")
  fi
  web_line="The web project: http://localhost:5173"
else
  web_line="The web project is not started (NO_WEB=1, or run npm install in web/ first)."
fi

echo "The host answers at $host_url."
echo "$web_line"
echo "Sign in as $admin_email with the development password $admin_password (kept in .dev/admin-password)."
