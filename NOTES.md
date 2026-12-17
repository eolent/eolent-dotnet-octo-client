# NOTES

A short log of stage OC6 (the whole client from an empty folder), oldest first: deviations from "What is decided", design choices a reader would not guess, and what is left.

## Process

- At the very start I ran `oracle --help` to see its options. It has no help, so it ran a real (recorded) oracle run that failed at startup (no `dev/up.sh` yet), and I printed the text of the `bin/oracle` wrapper script while checking why. I did not read the suites, the fake supplier's source, or any other OCTO client. After that I worked only from the failures the oracle printed.
- I made the application with `new_application` (`auth own`, `tenancy single`, `web true`), then `add_module`, `add_entity` ×5, `add_client`, `add_action` ×7, `add_job` ×3 and `add_migration`. Everything after that is hand edits of the generated files, plus the files listed below.

## Deviations from "What is decided"

1. **The web project was made with the application**, not added in a later stage: OC6 builds every stage in one run, and `--ui` on each entity needs `web/` to exist.
2. **Setting names.** The brief names three settings without giving full names. They are `Octo.Supplier.Capabilities` (string, default empty), `Octo.TestMode` (boolean, default true) and `Octo.AvailabilityDays` (integer, default 14), beside `Octo.Supplier.BaseAddress` and the secret `Octo.Supplier.ApiKey` that `add_client` made. All are tenant-scoped and read for each request.
3. **Which actions each state allows** (the brief fixes only `Unknown` and the examples):

   | State | Allowed actions |
   | --- | --- |
   | Draft | reserve |
   | OnHold | confirm, cancel, extend, read-back |
   | Confirmed | cancel, read-back |
   | Cancelled, Expired | read-back |
   | Failed | none |
   | Unknown | read-back, mark-failed |

   `mark-failed` is only for `Unknown`. Anything else answers `409 Octo.Bookings.ActionNotAllowed` without calling the supplier.
4. **The booking is committed in `Unknown` before each call to the supplier.** Then the call runs with no transaction open, and then the outcome is committed:
   - the supplier's answer is copied;
   - a refusal restores the earlier state and records `lastError` (409);
   - no answer leaves the booking in `Unknown` (200).

   So a process that dies during a call leaves the booking honestly in `Unknown`. Two concurrent actions on one booking also cannot both call the supplier: the second loses the version race and gets `412` (the kernel's `ConcurrencyConflictException`), not `409`.
5. **A read-back that gets no answer moves the booking to `Unknown` from any state.** That is the literal rule ("when a call gets no answer, the booking goes to Unknown"), even though a `GET` has no side effect.
6. **Kinds of failure.** "No answer" includes an answer that is not in OCTO's shape (a `200` with a body that cannot be read): what the supplier did is not known. A call that was never sent (circuit open, a setting missing) is treated like a refusal: `409` and no change of state.
7. **"The supplier has no booking with that uuid"** is `404`, or `400` with `error: INVALID_BOOKING_UUID`.
8. **Product name.** A product's `name` is OCTO's `internalName`, then `title` (from the content capability), then `reference`, then the id. Options and units work the same way.
9. **`updated` in the sync answer** counts the products in which anything changed: their fields, options or units. A second sync with nothing new answers `updated: 0`.
10. **Where a failed sync is recorded.** The caller gets the `409`, and the scheduled job's run fails with the message, which the jobs module keeps (`GET /api/v1/job-runs`). There is no separate "last sync" record.
11. **The scheduled read-back** runs every minute and picks only the bookings in `Unknown` whose `nextReadBackAt` is due. The delay is 1, 2, 4 … minutes, at most 6 hours. A refusal during the job is recorded in `lastError` and does not fail the run.
12. **`BookingUnitItem` has a `unitType` text field.** The generator refuses an entity without a string field. The service fills it from the unit, so what the client sends is ignored. Unit items can also be deleted (`--delete`), only while the booking is a draft. Only units of the slot's option are accepted.
13. **Bodies are optional for `cancel` and `refresh-availability`.** No body at all means "nothing given"; the generated endpoints refuse an empty body, so I edited them.

## Design choices a reader would not guess

- **Bulk reads go through `IOctoMirrorStore`**, beside the generated per-entity stores: all products, the options of many products, the slots of a window, the due bookings. The sync reads every page of `GET /products` first and only then changes the mirror, in one commit. A failure on page 3 therefore changes nothing.
- **A refresh keeps slots by their availability id.** It updates the slots that stay, adds new ones and removes the ones the supplier no longer sends in the window. A slot that stays keeps its row, so the bookings that name it keep their reference.
- **The Application layer never sees the kernel's HTTP types.** The Infrastructure client turns `OutgoingCallException` and OCTO error bodies into `SupplierCallException`, which has three kinds: `NotSent`, `NoAnswer` and `Refused`. Only OCTO's `error` and `errorMessage` are kept, never the rest of the body.
- **The headers are set in the client's registration** (`OctoModule`): `Octo-Capabilities` (sent empty when the setting is empty) and `Octo-Env: test` (a conditional header tied to `Octo.TestMode`). I checked against a local recorder that a base address with a path keeps it: `https://…/octo` becomes `GET /octo/products?limit=100`.
- **Login** (`src/OctoClient.Host/Login.cs`, `POST /api/v1/login`). The accounts come from configuration (`Accounts:Logins`):
  - a deployment gives a PBKDF2 hash (`pbkdf2-sha256$iterations$salt$hash`);
  - in Development only, a plain `Password` is accepted;
  - the dev scripts set it through environment variables.

  The administrator is `11111111-1111-4111-8111-111111111111`, which `appsettings.Development.json` lists in `Accounts:Administrators`.
- **Dev scripts** (`dev/`):
  - `up.sh` starts PostgreSQL in a container named `octoclient-dev-db` on `127.0.0.1:55432` (`DB_PORT` changes it), applies the migrations (`--migrate`), starts the host on `http://localhost:8000` and, when `web/node_modules` exists, the web dev server on `http://localhost:5173` (`NO_WEB=1` skips it).
  - **The web sign-in is `admin@octoclient.local`, with the development password that `up.sh` makes once into `.dev/admin-password` (git-ignored) and prints on the last line of its output.**
  - `token.sh` signs in with that password and prints the token.
  - `down.sh` stops everything and removes the container with its data, so every `up.sh` is a fresh deployment.
  - `connect.sh [base]` points the running host at a supplier (by default the fake one on 8099), with the key taken from `SUPPLIER_KEY`.
  - All state stays in `.dev/`.
- **For a person opening the pages:** run `fake-supplier --port 8099`, then `dev/up.sh`, then `SUPPLIER_KEY=fake-key dev/connect.sh`. Sign in at `http://localhost:5173`, open **Products → Sync from the supplier**, open a product option for its availability (**Refresh availability**, then **Book** on a slot), and finally **Bookings** for reserve, confirm, cancel, extend, read back and mark failed.
- **Web screens.** They are the generated `ListPage` and `RecordSection` screens, extended:
  - The products list has the sync action.
  - A product's page lists its options with each option's units.
  - An option's page has the availability section, with the refresh button and **Book** on each slot that can be booked. **Book** creates the draft and one unit item per person.
  - The booking page shows the state as a badge, the supplier's fields and `lastError`, and offers only the actions of its state. Their table, `booking-actions.ts`, mirrors `BookingStateMachine`. Confirm is a small form, because it needs the contact. A `409` shows the supplier's code: in the action's problem toast, in the confirm form, and afterwards in `lastError`.
- **Tests.**
  - .NET: 207 in all. They include `BookingWorkflowTests` (the state table, the supplier status mapping, the growing delay, and the rule of `Unknown`: no answer leads to `Unknown`, nothing but read-back and mark-failed works in `Unknown`, `POST /bookings` is never sent twice, the three outcomes of a read-back, refusals keep the state, the commit happens before the call), plus `MirrorTests`, `SupplierClientTests` against recorded OCTO answers, and `BookingUnitItemRulesTests`.
  - Web: 76 in all; `octo-pages.test.tsx` covers the three pages and the actions offered in each of the seven states.

## What is left

- No PRD or ERD for the module (the template asks for them first).
- The Czech texts of the new keys are not written; the English ones fall through.
- **Book** from a slot makes the draft and its unit items one call after another. If one item fails, the draft stays with the items made so far, and the booking page lets you add or remove items while it is a draft.
- Nothing was tried against a real supplier (no key, no network). Pricing, contact fields beyond name and e-mail, and `PENDING` confirmations are only mapped, not designed.
