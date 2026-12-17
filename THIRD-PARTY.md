# Third-party packages

The packages the host references directly, with their licences. Their own dependencies come with them (`dotnet list src/OctoClient.Host package --include-transitive` lists all of them); the web project's are `npx license-checker --production` in `web/`. A pull request that adds a package adds its row; `eolent job add` adds the jobs module's.

| Package | Licence | For |
|---|---|---|
| Eolent.Audit | Apache-2.0 | the audit trail and its read API |
| Eolent.Kernel.AspNetCore | Apache-2.0 | tenancy, permissions, problem details, OpenAPI |
| Eolent.Kernel.Data | Apache-2.0 | the data layer, the unit of work and the outbox |
| Eolent.Kernel.Data.PostgreSql | Apache-2.0 | PostgreSQL for the data layer |
| Eolent.Localization | Apache-2.0 | the texts of the modules in each language |
| Eolent.Settings | Apache-2.0 | the values of the modules' settings |
| Microsoft.EntityFrameworkCore.Design | MIT | migrations at design time (not published) |
| Npgsql.OpenTelemetry | PostgreSQL | the database's traces |
| OpenTelemetry.Exporter.OpenTelemetryProtocol | Apache-2.0 | sending traces and metrics |
| OpenTelemetry.Extensions.Hosting | Apache-2.0 | telemetry in the host |
| OpenTelemetry.Instrumentation.AspNetCore | Apache-2.0 | the requests' traces and metrics |
| OpenTelemetry.Instrumentation.Http | Apache-2.0 | the outgoing calls' traces and metrics |
| Eolent.Jobs | Apache-2.0 | the jobs module: the scheduler's runs and their operations |
| Eolent.Kernel.Http | Apache-2.0 | the typed client of the OCTO supplier (timeouts, safe retries, circuit breaker; referenced by the Octo module) |
