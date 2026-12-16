#!/usr/bin/env bash
# Starts the development stack: PostgreSQL in Docker (a fresh database every time), then the host in Development on http://localhost:8000; returns once /health/ready answers.
# Idempotent: what is already running is stopped first (dev/down.sh). Writes only inside the application folder (dev/.run/).
set -euo pipefail
cd "$(dirname "$0")/.." && cd "$(pwd -P)"
ROOT=$(pwd)
RUN="$ROOT/dev/.run"
export DB_PORT="${DB_PORT:-55433}"
CONTAINER="${OCTO_DB_CONTAINER:-octoclient-dev-db}"
HOST_URL="${HOST_URL:-http://localhost:8000}"

"$ROOT/dev/down.sh" >/dev/null 2>&1 || true
mkdir -p "$RUN"

docker run -d --name "$CONTAINER" -e POSTGRES_PASSWORD=postgres -e POSTGRES_DB=app_dev -p "127.0.0.1:${DB_PORT}:5432" postgres:17-alpine >/dev/null
for _ in $(seq 1 60); do
  if docker exec "$CONTAINER" pg_isready -U postgres -d app_dev >/dev/null 2>&1; then break; fi
  sleep 1
done
docker exec "$CONTAINER" pg_isready -U postgres -d app_dev >/dev/null

export ASPNETCORE_ENVIRONMENT=Development
dotnet build "$ROOT/src/OctoClient.Host" -nologo -v quiet >"$RUN/build.log" 2>&1 || { cat "$RUN/build.log"; exit 1; }
# Applies the migrations and exits (the host would also do it in Development; this way a failed migration stops here with its reason).
dotnet run --project "$ROOT/src/OctoClient.Host" --no-build -- --migrate
nohup env ASPNETCORE_URLS="$HOST_URL" dotnet run --project "$ROOT/src/OctoClient.Host" --no-build >"$RUN/host.log" 2>&1 &
echo $! >"$RUN/host.pid"

for _ in $(seq 1 90); do
  if curl -fsS "$HOST_URL/health/ready" >/dev/null 2>&1; then
    echo "The host answers on $HOST_URL."
    exit 0
  fi
  if ! kill -0 "$(cat "$RUN/host.pid")" 2>/dev/null; then
    echo "The host stopped; its log:" >&2
    tail -50 "$RUN/host.log" >&2
    exit 1
  fi
  sleep 1
done
echo "The host did not get ready in time; its log:" >&2
tail -50 "$RUN/host.log" >&2
exit 1
