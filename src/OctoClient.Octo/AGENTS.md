# AGENTS.md: the Octo module

<!-- eolent:generated: the eolent tool writes this block; the 8 KiB budget of this file counts only the text outside it -->
A module of an application on Eolent: five layer projects under `src/OctoClient.Octo/` (ADR 0004) and `tests/OctoClient.Octo.Tests/`; `module.json` in the Api project is the manifest. A module made with `--external true` has the application's prefix, outside the `Eolent.` namespace. Read the root `AGENTS.md` first.

- Add with the tools: `eolent entity add` (`add_entity`), `action add` (`add_action`), `job add` (`add_job`), `client add` (`add_client`), then `migrations add` (`add_migration`).
- Layout, how to add things, the rules that are easy to break, tests: [docs/agents/module-guide.md](docs/agents/module-guide.md).
- `ProductOption` is a mirror of the other side (key `supplierId` within `productId`): a sync writes it through `IProductOptionStore` (`FindByKeyAsync`, `Add`, `RemoveAsync`) in one unit of work; it has no create or update operation.
- `ProductUnit` is a mirror of the other side (key `supplierId` within `productOptionId`): a sync writes it through `IProductUnitStore` (`FindByKeyAsync`, `Add`, `RemoveAsync`) in one unit of work; it has no create or update operation.
- `AvailabilitySlot` is a mirror of the other side (key `supplierId` within `productOptionId`): a sync writes it through `IAvailabilitySlotStore` (`FindByKeyAsync`, `Add`, `RemoveAsync`) in one unit of work; it has no create or update operation.
<!-- eolent:end -->

## What the module is for

A client of one OCTO supplier (docs.ventrata.com): it mirrors the supplier's products, options, units and availability, and sends bookings to it. An operator connects it with the settings `Octo.Supplier.*`; staff browse the mirror and book in the web project.

## The module's own rules

- `Product` is a mirror too (key `supplierId`, unique index written by hand in `ProductModel`). The sync (`ProductSync`) reads every page first and only then writes, in one unit of work through `IOctoMirrorStore`; a failed call is `Octo.Supplier.Failed` (409) and changes nothing.
- Supplier ids are text as sent; never parse them. A slot keeps its start as sent (`localDateTimeStart`) and `localDate` beside it for the window.
- A booking is our state machine (`BookingStateMachine`, mirrored in `web/src/modules/octo/booking-actions.ts`: change both). Every call goes through `BookingWorkflow`: commit `Unknown` (in flight), call with no transaction open, commit the outcome. No answer leaves `Unknown`; only read-back and mark-failed leave it; nothing in `Unknown` sends `POST /bookings`.
- `ISupplierClient` throws only `SupplierCallException` (`NotSent`, `NoAnswer`, `Refused`); the Application layer never sees the kernel's HTTP types. `POST` is never retried (the kernel repeats only `GET`).
- The client's headers come from settings in the registration (`OctoModule`): never set the key, `Octo-Capabilities` or `Octo-Env` in code.
- The manifest test's update path loads the module with its manifest (the conditional header needs the declared setting `Octo.TestMode`).
