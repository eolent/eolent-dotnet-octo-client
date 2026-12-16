# Third-party packages

The packages this application adds beyond what the `eolent-app` template ships. The template's own packages (Eolent kernel and platform modules, EF Core, Npgsql, OpenTelemetry, xunit) are listed by the restore of `src/OctoClient.Host`.

| Package | Version | Licence | Why |
|---|---|---|---|
| Eolent.Jobs | `$(EolentVersion)` | Apache-2.0 | The scheduler's runs: the hourly product sync (`Octo.Products.Sync`) and the later availability and read-back jobs. |
