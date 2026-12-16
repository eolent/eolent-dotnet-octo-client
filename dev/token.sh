#!/usr/bin/env bash
# Prints a bearer token of the development operator: the account that appsettings.Development.json lists under Accounts:Administrators, an administrator of the built-in tenant (every
# permission of the module, settings included). Development only: the host refuses to mint a token elsewhere.
set -euo pipefail
cd "$(dirname "$0")/.." && cd "$(pwd -P)"
OPERATOR="${OCTO_DEV_OPERATOR:-0d0c7c4e-5d2b-4c38-9a51-2f1e3b6a7d01}"
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/OctoClient.Host --no-build -- --mint-token "sub=$OPERATOR" tenant=none | tail -1
