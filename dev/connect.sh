#!/usr/bin/env bash
# Points the running development host at a supplier, through the settings API, as an operator would: dev/connect.sh [base address] (default the local fake supplier, http://127.0.0.1:8099).
# The key is read from the environment, SUPPLIER_KEY, and never written to a file: SUPPLIER_KEY=... dev/connect.sh
set -euo pipefail
cd "$(dirname "$0")/.."
base="${1:-http://127.0.0.1:8099}"
: "${SUPPLIER_KEY:?set SUPPLIER_KEY to the supplier key}"
token="$(bash dev/token.sh)"
put() {
  curl -sf -o /dev/null -X PUT -H "Authorization: Bearer $token" -H 'Content-Type: application/json' -d "$2" "http://localhost:8000/api/v1/settings/$1"
}
put Octo.Supplier.BaseAddress "$(node -e 'process.stdout.write(JSON.stringify({ value: process.argv[1] }))' "$base")"
put Octo.Supplier.ApiKey "$(node -e 'process.stdout.write(JSON.stringify({ value: process.env.SUPPLIER_KEY }))')"
echo "The host now calls $base (the key is set; the API never returns it). Sync the products on the Products page."
