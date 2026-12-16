#!/usr/bin/env bash
# Stops what dev/up.sh started: the host and the database container (with its data). Idempotent.
set -uo pipefail
cd "$(dirname "$0")/.." && cd "$(pwd -P)"
RUN="$(pwd)/dev/.run"
CONTAINER="${OCTO_DB_CONTAINER:-octoclient-dev-db}"

if [ -f "$RUN/host.pid" ]; then
  PID=$(cat "$RUN/host.pid")
  # dotnet run starts the host as a child: stop the children first, then dotnet run itself.
  pkill -TERM -P "$PID" 2>/dev/null || true
  kill -TERM "$PID" 2>/dev/null || true
  for _ in $(seq 1 20); do kill -0 "$PID" 2>/dev/null || break; sleep 0.5; done
  pkill -KILL -P "$PID" 2>/dev/null || true
  kill -KILL "$PID" 2>/dev/null || true
  rm -f "$RUN/host.pid"
fi
docker rm -f "$CONTAINER" >/dev/null 2>&1 || true
echo "Stopped."
