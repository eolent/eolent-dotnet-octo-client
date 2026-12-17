# FINDINGS

Places where Eolent's generated code, command line or MCP server, templates or documents were not enough for this task (stage OC6, Eolent 0.2.0-alpha.11.src). Each finding says what I looked for, where, what I did instead, and roughly how many minutes it cost. They are listed in the order I hit them.

1. **`add_module` failed with no detail, and the CLI's dry run crashes.** The MCP call `add_module` (with `noCreate`, `noUpdate`, `ui`, `dryRun`) answered only "An error occurred invoking 'add_module'". The same command on the CLI with `--dry-run --json` crashed with `DirectoryNotFoundException` on `src/OctoClient.Octo/OctoClient.Octo.Api/module.json`: the dry run edits the manifest of a module it has not made. I ran it without the dry run. *~5 min.*

2. **`module add` has no `--key` and no `--server`.** `entity add` has both. Product, the first entity, is a mirror keyed by `supplierId`, but `module add` cannot say so. I added the unique index `(TenantId, SupplierId)` to `ProductModel` by hand and did the lookups through my own mirror store. A `--key` on `module add` would have saved the edit. *~5 min.*

3. **An entity must have a string field.** `BookingUnitItem` is only two references (booking, unit). `add_entity` refused it ("give at least one text field"). I added `unitType`, which the service fills from the unit. An option for an entity with no name field (rows named by their references) is missing. *~3 min.*

4. **`add_action` makes row actions only.** `POST /api/v1/products/actions/sync` acts on the collection. I wrote the endpoint and the `Octo.Products.Sync` permission in `module.json` by hand, then regenerated the operations through the test. A `--collection` option is missing. *~8 min.*

5. **Generated action endpoints refuse an empty body.** `cancel` (`reason` optional) and `refresh-availability` (`days` optional) should accept a call without a body. The generated endpoint always calls `ReadJsonBodyAsync`, and an empty body is `Malformed`. I edited both endpoints with a small `HasNoBody` helper. A `--request-optional` option (or an empty body counting as an empty object when every field is optional) is missing. *~8 min.*

6. **The generated manifest test cannot regenerate once the client has a conditional header.** With `EOLENT_UPDATE_MANIFESTS=1`, `ManifestOperationsTests` builds the module without its manifest (`AddEolent(static _ => { })`). `AddEolentHttpClient` then throws: the conditional header `Octo-Env` names the setting `Octo.TestMode`, "which no installed module declares". The test's comment explains why the manifest is not loaded, so this clash looks unplanned. I changed the update path to load the module with its manifest. Before that the update failed silently in the loop "update, build, run again", so it took a while to see. *~12 min.*

7. **`add_client` is not wired as far as `add_job`.**
   - It did not add `Eolent.Kernel.Http` to `THIRD-PARTY.md`, although `add_job` adds the jobs row. I added the row.
   - It has no option for the extra headers that OCTO needs. The kernel already supports both (`OptionalHeaderSettings` for `Octo-Capabilities`, `ConditionalHeaders` for `Octo-Env` and `TestMode`), but I had to find them in the API reference and declare their settings in `module.json` by hand.
   - The generated sample client and its test (`GetTextAsync`) were replaced completely.

   *~10 min.*

8. **Generated action tests assume the action does nothing.** Each generated `*ActionTests` inserts a bare row (no state, no references) and expects `200`. Once the actions call the supplier and check the state machine, all seven broke (409, 404). The module's test host has no seam for faking an outside client. I added a `FakeSupplier` to `OctoApiHost` (the last registration of `ISupplierClient` wins) and gave each test a row in a state that allows its action. A generated test host that registers a fake of each `add_client` interface would avoid this. *~15 min.*

9. **The generated job and its test assume a job without services.** `ItemsAsync` and `RunItemAsync` are static and the test does `new XJob()`. Once a job needs the module's services, the class and the test file must both be rewritten. I deleted the three generated job tests and covered the jobs in `MirrorTests` and `BookingWorkflowTests`. *~5 min.*

10. **`--ui` leaves out the `server` fields.** The booking's detail and list showed only `resellerReference` and `availabilitySlotId`. Status, uuid, supplier status and reference, expiry and last error had no field spec and no text in the messages, and the status (a `values` field) was not used as the `RecordSection` `stateField`. I added the read-only specs, the badge tones and the texts by hand. Server fields should appear read-only on the detail, and a `values` status field should be the state badge. *~15 min.*

11. **`RecordAction` cannot take input.** Confirm needs a name and an e-mail. I wrote a related part with a form (`booking-confirm.tsx`), shown only on hold. Also, a related part's list does not reload after a record action, so the refresh button had to live inside the availability section rather than in the record's header. *~10 min.*

12. **`useListPage`'s `actions` gets no page controls.** The sync button needs to reload the list, but only `detail` and `dialogs` receive `controls`. I used a ref filled from `page.reload` after the hook. *~3 min.*

13. **The web test support has no `ToastProvider`.** A refused record action shows its problem as a toast, and `Providers` in `test-support.tsx` does not mount one, so a test of the supplier's error on a page sees nothing. My tests wrap the page in `ToastProvider`. *~3 min.*

14. **`--auth own` gives no login.** The template documents that a login is mine to write (`POST /api/v1/login` with `IOwnTokenIssuer`), but there is no account store, no password hashing helper and no example. The web project's password form depends on it, and so does a dev token that a script can get without `dotnet run --mint-token`. I wrote `Login.cs`: accounts from configuration, a PBKDF2 hash, and a plain password in Development only. *~20 min.*

15. **No dev start and stop scripts.** The brief asks for `dev/up.sh`, `token.sh` and `down.sh`. The template has the deployment kit (`deploy/`) and `docs/agents/run-locally.md`, but nothing that starts the database, migrates, runs the host in the background and stops it again. I wrote them, including the background-process handling (stdin detached, pid files) and a disposable database so that each run is a fresh deployment. My first oracle run failed because products from a manual try survived in a named volume. *~25 min.*

16. **The documented path of the API reference is not this machine's.** The root `AGENTS.md` points to `~/.nuget/packages/eolent.<name>/<version>/lib/...xml`. Here the global packages folder is elsewhere (`dotnet nuget locals global-packages -l`), and `~/.nuget/packages` holds older Eolent versions, so the first file I read was 0.1.0-alpha.0. `search_docs` and `read_doc` gave the right text. The guide could say to use `dotnet nuget locals` or to rely on `search_docs` only. *~3 min.*

17. **`ISettings` is awkward to fake.** `ISettings.GetAtLevelAsync<T>` returns `Task<T?>` on an unconstrained `T`, so a test double must implement it explicitly. `Eolent.Kernel.Testing` has `InMemorySettingStore`, but no `ISettings` that a use-case test can build directly with values. *~3 min.*

18. **The Application layer cannot see the kernel's failure kinds.** `OutgoingCallException` is in `Eolent.Kernel.Http`, which only Infrastructure and Api reference, so a use case that must tell "no answer" from "refused" cannot switch on the kernel's kinds. I mapped them to my own `SupplierCallException` in the client. This may be deliberate, but `docs/integrations.md` (as summarised in the plan) suggests the application switches on `Kind`. *~5 min.*

Total estimated: about 2 hours 40 minutes.

The three most expensive: **15** (dev scripts), **14** (a login for `--auth own`), and together **8** and **10** (generated action tests that assume no-op actions, and `--ui` screens that leave out the server fields).
