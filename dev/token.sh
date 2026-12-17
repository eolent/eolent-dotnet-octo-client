#!/usr/bin/env bash
# Prints a bearer token of the development administrator (every permission, may set settings): the login of the running host, with the password dev/up.sh made.
set -euo pipefail
cd "$(dirname "$0")/.."
password="$(cat .dev/admin-password)"
body="$(printf '{"email":"admin@octoclient.local","password":"%s"}' "$password")"
curl -sf -X POST -H 'Content-Type: application/json' -d "$body" http://localhost:8000/api/v1/login | node -e 'let s="";process.stdin.on("data",d=>s+=d).on("end",()=>process.stdout.write(JSON.parse(s).token))'
echo
