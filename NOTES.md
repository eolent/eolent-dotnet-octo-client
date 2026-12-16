# NOTES

A short log, newest last: deviations from the brief's "What is decided", design choices a reader would not guess, and what is left.

## Stage OC2: application, connection, products mirror

### Choices

- **Sign-in: `--auth own`.** The application issues and checks its own tokens, so `dev/token.sh` can mint a token with the host's `--mint-token` (Development only) without running an identity provider. The template's `OwnGrantStore` grants nothing; it now makes the accounts listed in `Accounts:Administrators` tenant administrators (every tenant permission, settings included). Only `appsettings.Development.json` lists one, the development operator `0d0c7c4e-…7d01` that `dev/token.sh` uses. An account id is not a secret. There is no login or account table yet; a deployment lists its operators through `Accounts__Administrators__0`.
- **Product `name`** comes from OCTO `internalName`, because core OCTO has no `title` (that needs `octo/content`). The product also keeps `internalName` and `availabilityType`; options keep `internalName` and `isDefault`; units keep `internalName`, `type` and `reference`.
- **Matching.** A product is matched on the supplier's id. An option is matched on (product, supplier id) and a unit on (option, supplier id), because the supplier reuses `DEFAULT` and `ADULT` across products. Unique indexes enforce this: `(tenant, supplierId)`, `(tenant, productId, supplierId)` and `(tenant, productOptionId, supplierId)`.
- **Counts.** `added` and `removed` count products. `updated` counts existing products where something changed: the product's own fields, or any of its options or units (added, changed or removed). A sync where nothing changed answers `0/0/0`.
- **The sync** (`ProductSyncService`) reads every page from the supplier before touching the database. It then applies the whole difference in one serialisable unit of work (`ExecuteSerializableAsync`) with one commit. A failed call writes nothing. A list that repeats an id, or has an id that is empty or longer than 200 characters, is refused the same way (409) before anything is written.
- **Errors.** A failed call is a `SupplierCallException` with one of three kinds: `Refused` (an error status or a body that is not OCTO), `NoAnswer` (a timeout, a dropped connection, an open circuit) or `NotConfigured` (no key, or an address that is not allowed). The endpoint answers `409` with code `Octo.Supplier.Refused`, `Octo.Supplier.NoAnswer` or `Octo.Supplier.NotConfigured`. The supplier's code (`error/errorCode`, for example `FORBIDDEN/CONNECTION_NOT_FOUND`) is in `detail` and in the extension `supplierError`. The codes are declared in `module.json` (`errors`) with messages in `i18n/en.json`.
- **Headers.** The kernel adds `Authorization: Bearer <Octo.Supplier.ApiKey>`, only toward the base address. The client's own code adds `Octo-Capabilities` from `Octo.Supplier.Capabilities` (default `octo/pricing`) and `Octo-Env: test` while `Octo.Supplier.TestMode` is true (default true). It does not use the kernel's `HeaderSettings` because that option cannot send an empty value, which OCTO allows, and cannot send a header that depends on a boolean.
- **Settings added:** `Octo.Supplier.Capabilities` (string), `Octo.Supplier.TestMode` (boolean), `Octo.Availability.Days` (integer, default 14; read by `SupplierSettings`, used from OC3). All are tenant scope.
- **Retries.** The kernel's default stays in place: 2 retries, for GET/HEAD/OPTIONS only. So `POST /bookings` (OC4) is never repeated unless a request is marked `SetRetryable`, which this module will not do for it.
- **The job** `Octo.Products.Sync` (hourly, `0 * * * *`, UTC) calls the same service. A failure throws, the jobs module records the run as failed with the error code, and the mirror is untouched. The host now has the jobs module (`Eolent.Jobs`, listed in `THIRD-PARTY.md`).
- **dev scripts.** `dev/up.sh` uses its own container (`octoclient-dev-db`) on port `55433`, because another application's database holds 5432 on this machine. Every `up.sh` starts from a fresh database: it runs `down.sh` first. The host runs in Development on `http://localhost:8000`. Logs and the pid are in `dev/.run/` (ignored by git). The scripts `cd` to the physical path (`pwd -P`), because a build started through `/var/...` instead of `/private/var/...` failed with missing reference assemblies.

### Deviations

- **Pagination cursor sent twice.** Ventrata's pagination page says to send the `Octo-Next-Page` value back as `page`. The fake supplier ignores `page` and reads `cursor` (with `page` alone it serves page one again, forever). The client therefore sends the same opaque value as both `page` and `cursor` (`SupplierClient.CursorQuery`). Both kinds of supplier then read the right page, and an extra query parameter should be harmless to a real supplier. A guard stops after 1000 pages (`TOO_MANY_PAGES`, a 409).

### Left

- The official `products.hurl` fails at line 18 on hurl 8.1.0 for a reason in the suite, not the application (FINDINGS.md, item 1). A copy with only the hurl-incompatible filters rewritten (`nth 0` removed, `includes` replaced by `==` on one-match filters, and the two header-log checks verified by hand from `/__fake/log` instead) passes all 14 requests against this application. `products-failures.hurl` passes unchanged.
- No sync error is kept outside the jobs module's run record and the log. A sync started through the API answers the 409 and logs a warning without the key.
- Availability, bookings and screens come in OC3 to OC5.

## Stage OC3: the availability mirror

### Choices

- **`AvailabilitySlot`** (made with `add_entity`, `noCreate`/`noUpdate`): `supplierId` (the availability id, kept as the supplier sends it), `productOptionId`, `localDate`, `localDateTimeStart`, `localDateTimeEnd`, `allDay`, `available`, `status`, `vacancies`, `capacity`. `localDateTimeStart`/`End` are **strings, exactly as the supplier sends them**, with the local offset. A `datetime` field would turn them into UTC and lose the local time a person books. `localDate` (the date part of the start) is ours: it is what the window replaces by. `status` is free text, not a fixed list, so a status OCTO adds later does not break the refresh. `vacancies` and `capacity` are null when the supplier sends none (FREESALE).
- **Indexes** (changed by hand from the generated ones): unique `(tenant, productOptionId, supplierId)`, because an availability id is a local date-time and repeats across options; and `(tenant, productOptionId, localDate)` for the window.
- **The window** is the product's today in the product's time zone (`TimeZoneInfo`, IANA ids), plus the `days - 1` days after it. UTC is used when the product has no time zone or one the machine does not know. `days` must be between 1 and 366 (a 400 otherwise). Without a body or without `days`, the window comes from the setting `Octo.Availability.Days`.
- **The refresh is a replace, matched on the availability id.** A slot the supplier still answers keeps its row and id, with its fields updated. A new one is added, and one no longer answered inside the window is removed. Slots outside the window (yesterday's, or past the window) are left alone. A slot the supplier answers outside the asked window is not kept, so `slots` counts the slots in the window. I kept stable ids so that bookings (OC4) can keep `availabilitySlotId` across refreshes.
- **The order of a refresh**: read the option and its product, then call the supplier with no transaction open, then validate the answer (a repeated id, a start without a `YYYY-MM-DD` date, or an id too long for the column is a 409 `INVALID_RESPONSE`/`DUPLICATE_ID`), and only then apply the difference in one serialisable unit of work. A failed call writes nothing, so the slots stay as they were.
- **The supplier call** is `POST /availability` with `productId`, `optionId`, `localDateStart` and `localDateEnd`. It is marked `SetRetryable`: OCTO documents it as a query, so it may be repeated after a transient failure like a GET. `POST /bookings` will not be marked.
- **Permission** `Octo.AvailabilitySlots.Refresh` for the action `octoProductOptionsRefreshAvailability`. The path parameter is `{productoptionId}`, like the generated routes of the option.
- **The job** `Octo.Availability.Refresh` (`*/15 * * * *`, UTC, per tenant) refreshes every option with the window of the setting, one option after the other. An option that fails keeps its slots and does not stop the others. If any option fails, the run throws the first failure at the end, so the jobs module records the run as failed. An option that the product sync removed meanwhile (404) is skipped.
- **The product sync now also removes the slots of the options it removes** (`IProductMirrorStore.RemoveSlotsAsync`), in the same commit. A slot never outlives its option.

### Left

- The job refreshes options one after the other, with one supplier call each. With many options a run is as long as the sum of the calls. `POST /availability/batch` would cut this, but the fake supplier and the suites do not use it.
- Bookings (OC4) will refer to a slot. A refresh that removes a slot a booking refers to is not yet handled (the booking keeps the supplier's availability id).
