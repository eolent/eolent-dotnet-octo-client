# Run it locally

Reference for the section "Run it locally" of [AGENTS.md](../../AGENTS.md).

The development database listens on `127.0.0.1:DB_PORT` (5432 when `DB_PORT` is unset), and without `APP_CONNECTION` the host connects to `localhost:DB_PORT`, database `app_dev`. If `docker run` says the port is already allocated, another database holds it: export another `DB_PORT` (for example 5433) in the shell that starts the database and in the one that runs the host. Use only the database this application started: never point `APP_CONNECTION` at another application's database, and never change its rows by hand to make sign-in or a check pass.

Run it locally: a PostgreSQL database (`docker run -d -e POSTGRES_PASSWORD=postgres -e POSTGRES_DB=app_dev -p "127.0.0.1:${DB_PORT:-5432}:5432" postgres:17-alpine`), then

```bash
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/OctoClient.Host    # listens on http://localhost:5000; creates the tables from the model while there is no migration
TOKEN=$(ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/OctoClient.Host --no-build -- --mint-token sub=11111111-1111-4111-8111-111111111111 tenant=none)
curl -H "Authorization: Bearer $TOKEN" http://localhost:5000/api/v1/settings    # the settings of the modules and their values; 401 without the token
curl -X PUT -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" -d '{"value": "..."}' http://localhost:5000/api/v1/settings/<Module>.<Name>    # set one (Settings.Settings.Manage)
```

The account `11111111-1111-4111-8111-111111111111` is in `Accounts:Administrators` of `appsettings.Development.json`, so `OwnGrantStore` gives it every permission: as the administrator of a tenant (settings, audit and every module's permissions), and at host level every permission of scope host. Any other account holds nothing (403) until your own grants say otherwise. `appsettings.json` lists nobody: do not put the development account into a deployment.
