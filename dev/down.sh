#!/usr/bin/env bash
# Stops what dev/up.sh started: the web project, the host and the database container with its data (the next dev/up.sh is a fresh deployment; .dev/admin-password is kept).
# KEEP_DB=1 keeps the database running with its data.
set -uo pipefail
cd "$(dirname "$0")/.."
for name in web host; do
  pid_file=".dev/$name.pid"
  if [[ -f "$pid_file" ]]; then
    pid="$(cat "$pid_file")"
    pkill -P "$pid" 2>/dev/null || true
    kill "$pid" 2>/dev/null || true
    for _ in $(seq 20); do kill -0 "$pid" 2>/dev/null || break; sleep 0.25; done
    kill -9 "$pid" 2>/dev/null || true
    rm -f "$pid_file"
  fi
done
if [[ "${KEEP_DB:-}" != "1" ]]; then
  docker rm -fv octoclient-dev-db >/dev/null 2>&1 || true
fi
exit 0
