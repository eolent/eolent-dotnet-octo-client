# AGENTS.md

Guidance for AI coding agents (and humans) working in this solution. It is an application built on [Eolent](https://github.com/eolent/eolent), the open-source modular framework for multi-tenant business applications. The specification, the architecture decisions (ADRs), and the product and data designs (PRDs and ERDs) of Eolent live in that repository; **when this code and the specification disagree, the specification wins.**

## This application's own rules

- **Sign-in.** `POST /api/v1/login` is the host's own (`src/OctoClient.Host/OwnLogin.cs`): accounts come from `Accounts:Logins` (id, email, name, a PBKDF2 `PasswordHash` that `dotnet run --project src/OctoClient.Host -- --hash-password` prints from standard input; never a password). Who is an administrator is `Accounts:Administrators`. `dev/up.sh` makes a password for the development operator once (`dev/.run/admin-password`, ignored by git), passes only its hash to the host, and prints it.
- **Screens.** `web/src/modules/octo/` started from `eolent-web screens --definition src/OctoClient.Octo/entities/<Entity>.json` and is edited by hand since (the booking actions, the confirm form, the slots and Book, the sync). Do not regenerate over it; `booking-actions.ts` mirrors `BookingStateMachine.Allows` and must change with it.
- Read `NOTES.md` (decisions, newest last) before changing the Octo module.

## Layout

```
OctoClient.slnx                    the solution
Directory.Build.props             shared settings (warnings are errors: the layer rules are enforced through them)
Directory.Packages.props          every package version, only here; the Eolent packages share one version
src/OctoClient.Host/               the host: wiring of modules, tenancy, authorization, data, audit, localization
src/OctoClient.<Module>/           one folder per module, five layer projects each (added with the eolent-module template)
tests/OctoClient.Architecture.Tests/   the architecture rules applied to this solution
```

## The `eolent` command line and its MCP server

`eolent module add`, `eolent entity add` and `eolent migrations add` (all with `--dry-run` and `--json`) do the scaffolding; do not copy files by hand. `.mcp.json` registers `eolent mcp`, the development-time MCP server, for agent clients that read it: tools to list the modules and manifests, search the documents, and run those commands. It starts the server with `dnx Eolent.Cli@<the Eolent version of this application> --yes mcp`, so no global tool is needed (the .NET SDK runs it) and the server matches the packages the application builds against; its `env` turns on NuGet's package signature check (`DOTNET_NUGET_SIGNATURE_VERIFICATION=true`), which is otherwise skipped on some platforms, for the download of the tool by `dnx`; the server does not pass the variable on to the programs it starts (restores, builds, tests), which run as they would from your shell. When you raise `EolentVersion` in `Directory.Packages.props`, raise the version in `.mcp.json` and `eolentVersion` in `eolent.json` with it (`eolent.json` at the root marks the stack, `dotnet`, and the Eolent version of this application for tools such as the Claude plugin). When the packages come from a local feed and that version is not on nuget.org, run `eolent mcp` from an installed tool instead. The tool beside each command:

| Command | MCP tool |
|---|---|
| `eolent new <Name> [--tenancy single\|multi] [--auth oidc\|own] [--here] [--web]` | `new_application` (`tenancy`, `auth`; `here`: make the application in the folder the server was started in, which may hold hidden files such as `.git` and the files of a repository (`README`, `LICENSE` and the like, not changed; an existing `README.md` is kept) and nothing else, instead of a subfolder named `<Name>`) |
| `eolent module add <Name> --entity <Entity> [--field ...] [--ui]` | `add_module` (`fields` for the first entity's fields) |
| `eolent entity add <Entity> --module <Module> [--field ...] [--ui]` | `add_entity` |
| `eolent migrations add <Name>` | `add_migration` |
| `eolent migrations apply` | `apply_migrations`, **only** when the server is started with `eolent mcp --allow-database` (off by default: without it the tool is not in the list; ask the person to run the command) |
| `eolent web add` | `add_web_project` |
| `eolent web sync` | `sync_web_client` |

A guide that names a command means the tool beside it, with the same options (`dryRun` is `--dry-run`).

**The kernel's types** (`IGrantStore`, `MapEolentAccess`, `ConflictRetry`, `TenancyOptions.BuiltInTenantId`, `EolentPreconditions.RetriesOnConflict` ...) are documented too: `search_docs` with the type or member name finds the section of the API reference that the tool ships (`read_doc` returns it), from the version that is installed. The same text is the XML documentation beside each package's assembly (`~/.nuget/packages/eolent.<name>/<version>/lib/<framework>/*.xml`). The reference covers the kernel packages only (`Eolent.Kernel*` and `Eolent.Architecture`), not the module packages or the tool: a type that is not in the results may still exist outside them or need a shorter query, so try the bare type name once before concluding that it is absent, and never write a replacement for a kernel type before that.

**The web kit** (`AuthSession`, `createClientFor`, `parseError`, `useChange`, `useAsk` ... of the `@eolent/*` packages) is documented the same way once the web project's packages are installed (`npm install` in `web/`): `search_docs` with the name finds the section of that package's `README.md` (`read_doc` returns it; the paths are `eolent-docs/kit/<package>.md`). Without the packages installed there is nothing to search, so install them first; the `.d.ts` files in `node_modules/@eolent/*` are the exact signatures.

## Add a module

```bash
dotnet new install Eolent.Templates
dotnet new eolent-module -n Billing --entity Invoice --plural Invoices --prefix OctoClient --external true
dotnet restore
```

(`eolent module add Billing --entity Invoice --field name:string:required --field total:decimal` does all of this, wires the host and gives the first entity its fields; the MCP tool is `add_module`. `--external true` means a module with the application's own prefix, outside the `Eolent.` namespace: its projects are `OctoClient.Billing.*` and use the Eolent packages. Without it the module is one of the eolent-dotnet repository itself, with the prefix `Eolent`.)

It creates `src/OctoClient.Billing/` and `tests/OctoClient.Billing.Tests/` and adds them to the solution. Then: reference `OctoClient.Billing` from `src/OctoClient.Host`, add `using OctoClient.Billing.Api;`, `modules.AddModule(new BillingModule());` and `app.MapEolentBilling();` to `Program.cs` where it says so, and read the module's own `AGENTS.md`. Commit the `packages.lock.json` files that the restore creates.

Keep a module's `AGENTS.md` within 8 KiB and this file within 22 KiB: some agents (OpenAI Codex) read at most 32 KiB of `AGENTS.md` files together and silently drop the rest. **The file as generated is at most 18 KiB, so at least 4 KiB of the 22 are for your own rules** (the template's CI fails a version that leaves less); put them where an agent reads them first, and a longer reference part into `docs/agents/` beside this guide, named from it and listed in its `llms.txt`.

Write the PRD and the ERD of a module before its code (the hub's `docs/prd/` and `docs/erd/` show how) and name tests after the PRD requirement they check.

## Health, logs and telemetry

`/health/live` (the process answers) and `/health/ready` (the database answers and no migration is pending) need no token and show only a status and reason codes. In Production the console logs JSON (`appsettings.Production.json`) and every line written during a request carries its `TraceId`, the one the problem details quote. Telemetry is off until `OTEL_EXPORTER_OTLP_ENDPOINT` is set (then traces and metrics of requests, outgoing HTTP calls and the database are exported over OTLP; `OTEL_SERVICE_NAME` renames the service).

## Database, migrations and the image

The application owns its migrations. `eolent migrations add Initial` (MCP tool `add_migration`, name `Initial`) writes the first one (it needs the `dotnet-ef` tool; `Microsoft.EntityFrameworkCore.Design` is a design-time reference of the host and the files it writes are generated code to the analyzers); commit them and the `packages.lock.json` files. `eolent migrations apply` (MCP tool `apply_migrations`, only with `eolent mcp --allow-database`) or `dotnet run --project src/OctoClient.Host -- --migrate` applies them and exits (0 when the schema is current, 1 with the reason). In Development the host applies the migrations itself as soon as there is one and builds the tables from the model while there is none: **a database that the model made cannot be migrated**, drop it once after adding the first migration. The `Dockerfile` builds the image (`docker build -t octoclient-host .`; unprivileged user, port 8080, Production). `deploy/compose.yaml` runs the application on one machine (`postgres`, `migrate`, `host` and `caddy`, the only public service), and `deploy/` has the backup, restore and restore-drill scripts. The step by step guide is [DEPLOYMENT.md](DEPLOYMENT.md); the services, `deploy/.env`, `COMPOSE_PROFILES`, the web service and the backup and restore commands are in [docs/agents/deployment.md](docs/agents/deployment.md).

## How people sign in: the host's own tokens

This application was generated with `--auth own`: the host issues and checks its own tokens, there is **no identity provider and no identity module**. What is in place, and what is yours:

1. **Authentication** (`Program.cs`): `builder.AddEolentOwnTokens(options => options.Issuer = "OctoClient")` checks bearer tokens (HS256 only; the claim `sub` is the account's id; the issuer is also the audience unless `options.Audience` says otherwise). **Issuing is yours:** your login use case verifies an account's password (the accounts, the hash and the login endpoint are your application's own) and returns `IOwnTokenIssuer.Issue(accountId, null)`: a token without a tenant is a user of the built-in tenant.
2. **Grants** (`OwnGrantStore`): an `IGrantStore` that grants nothing, so every operation that needs a permission answers 403 until you replace it with what your own tables say an account may do (`Grants.None` for nobody). A module of yours serves `GET /api/v1/me/access` with `app.MapEolentAccess("<module>")` (map it in the module's manifest test too).
3. **The signing key**: `Tokens:SigningKey` (environment `Tokens__SigningKey`), at least 32 bytes, random, a secret of the deployment and in no file you commit. `appsettings.Development.json` carries a key that starts with `development-only-`; a host outside Development does not start with a missing, short or development key (the message names the setting and never prints the key). Note that `dotnet run` without a launch profile is Production: run `--manifests=check` and `--openapi=` with `ASPNETCORE_ENVIRONMENT=Development`.
4. **The tenant** is built in (`Eolent:Tenancy`, see "The deployment mode"): nothing to create at the first start.
5. **A development token** for tests, the conformance suite and a terminal: `ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/OctoClient.Host -- --mint-token sub=<uuid> tenant=none` prints a token for that user of the built-in tenant. It refuses outside Development and there is no endpoint for it.
6. **The conformance suite** runs in its single mode against this host (the fixtures say `"tenancy": "single"` and name the built-in tenant): there is no second tenant and no host principal to set up.

The deployment kit (`deploy/`) asks for `TOKENS_SIGNINGKEY`, nothing of an identity provider, and has Caddy proxy `/api` and `/openapi` to the host (`COMPOSE_PROFILES=api`; with a web project, `web` serves it too). A web project for this host (`--web`, `eolent web add`) signs in with a password form on the kit's `createPasswordSession` over **your login endpoint**: see "The web project" below.

## The deployment mode

This application is a **single deployment** (hub ADR 0017; `eolent new --tenancy single`, the default): one organisation runs it, and all of its data belongs to one **built-in tenant** whose id is `Eolent:Tenancy:BuiltInTenantId` in `appsettings.json`, generated when the application was made. **Keep that id**: the rows of every tenant-scoped table carry it, so a changed id hides the data written so far (and moving to a multi deployment later keeps it as the first tenant's id). There is no tenants module, no tenant resolution (`X-Eolent-Tenant` and the host name are ignored) and no host principal: every signed-in person is a user of the built-in tenant, and a token needs no `tenant_id` claim (one that names another tenant is refused). Operations meant for host operators answer 404 and are not in the API description. Modules are written as for any Eolent application, tenant-scoped (`ITenantScoped`), so the same code runs in a multi deployment. The application can become one later and keep its data ("From one organisation to many tenants" in [DEPLOYMENT.md](DEPLOYMENT.md)); the other direction is not supported.

## Packages, lock files and the licence list

The `Eolent.*` packages come from nuget.org and the `@eolent/*` web kit from npm, all at this application's Eolent version. **Commit the `packages.lock.json` files** that `dotnet restore` writes (the image restores in locked mode). Packages you build yourself, a restore that fails with `NU1403` and the licence list of what you ship: [docs/agents/packages.md](docs/agents/packages.md).

## Rules (the architecture tests fail a pull request that breaks them)

- A module has five projects: Domain, Contracts, Application, Infrastructure, Api. Layers depend inward only (Domain and Contracts on nothing, Application on Domain and Contracts, Infrastructure on those, Api on Application, Infrastructure and Contracts).
- A module uses another module through its **Contracts** project only, and lists it under `dependencies` in its `module.json` (ADR 0009). Never read another module's tables, never put a foreign key across modules.
- Each layer bans namespaces (Domain: no EF Core, no ASP.NET Core, no HTTP; Application: no EF Core, no ASP.NET Core; and so on): see the `BannedSymbols.txt` files of the `Eolent.Architecture` package. The compiler reports a banned namespace used in an expression as `RS0030`; the architecture tests also check the compiled types.
- A module's data is tenant-scoped (`ITenantScoped`) unless its manifest says otherwise; never write `TenantId` yourself and never bypass the tenant filter.
- Entities that are changed need a version (`IVersioned`) and endpoints that change them check `If-Match`; creating endpoints that may be repeated are idempotent. The module template shows all of it.

## Configure before the host runs

- **Authentication**: `Tokens:SigningKey` (appsettings or environment `Tokens__SigningKey`) is the key the host signs and checks its tokens with; see "How people sign in: the host's own tokens" above. Nothing else is needed to validate a token.
- **The tenant** is built in: `Eolent:Tenancy` in `appsettings.json` (`Mode` `Single`, `BuiltInTenantId`, `BuiltInTenantName`, the name the web project's header shows). See "The deployment mode" above.
- **Accounts, roles and grants** are the application's own (see `OwnGrantStore`); there is no identity module, so there are no `/api/v1/users` or `/api/v1/roles` endpoints. Every account is a user of the built-in tenant.
- **Database**: `APP_CONNECTION` is the PostgreSQL connection string (unset: `localhost:DB_PORT`, 5432 by default; if the port is taken, set another `DB_PORT` for `docker run` and the host). Use only the database this application started, never another one, and never change rows by hand. The host creates the tables from the model for development; an application owns migrations (`docs/data-layer.md` in the eolent-dotnet repository).

## The web project and running it locally

`eolent new <Name> --auth own --web` (tool `new_application` with `auth` and `web`) or `eolent web add` (tool `add_web_project`) creates `web/`: a Vite and React application on the Eolent kit (`@eolent/*`) with **a password sign-in form** over your login, no identity provider settings. **The host must have, and it is yours to write:** a login at `POST /api/v1/login` that takes `{ "email", "password" }` and answers `{ "token": "<IOwnTokenIssuer.Issue(accountId, tenantId)>" }`, and the access endpoint of your first module (`app.MapEolentAccess("<module>")`). Run `eolent web sync` (tool `sync_web_client`) after changing an endpoint. How the session works, what is deployed with `COMPOSE_PROFILES=web` and how to run the host locally with a development token: [docs/agents/web-project.md](docs/agents/web-project.md) and [docs/agents/run-locally.md](docs/agents/run-locally.md).

## Checks

```bash
dotnet format --verify-no-changes   # the layout, usings and naming of .editorconfig (the build fails on layout and naming); `dotnet format` fixes what it reports
dotnet build
dotnet test
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/OctoClient.Host -- --manifests=check   # manifest operations match the endpoints; needs no database; Development because a Production host refuses the empty signing key
```
