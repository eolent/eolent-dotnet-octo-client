// @vitest-environment jsdom
// The three pages of the OCTO client: what each shows, and which actions a booking in each state offers (stage OC5 of the brief).
import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { ApiError } from "@eolent/api-client";
import { ToastProvider } from "@eolent/shell";
import { Providers, fakeClient, stubDialogs } from "../../test-support.tsx";
import { bookingActionsOf } from "./booking-actions.ts";
import { unitItemsOf } from "./book-from-slot.tsx";
import { BookingPage } from "./booking.tsx";
import { octoMessages } from "./index.ts";
import { ProductOptionPage } from "./product-option.tsx";
import { ProductPage } from "./product.tsx";

afterEach(cleanup);
stubDialogs();

const list = (items: readonly unknown[]) => () => ({ items, nextCursor: null });
const all = [
  "Octo.Products.Read",
  "Octo.Products.Sync",
  "Octo.ProductOptions.Read",
  "Octo.ProductOptions.RefreshAvailability",
  "Octo.ProductUnits.Read",
  "Octo.AvailabilitySlots.Read",
  "Octo.Bookings.Read",
  "Octo.Bookings.Create",
  "Octo.Bookings.Reserve",
  "Octo.Bookings.Confirm",
  "Octo.Bookings.Cancel",
  "Octo.Bookings.Extend",
  "Octo.Bookings.ReadBack",
  "Octo.Bookings.MarkFailed",
  "Octo.BookingUnitItems.Read",
  "Octo.BookingUnitItems.Create",
];

function show(client: ReturnType<typeof fakeClient>["client"], page: React.ReactNode, permissions: readonly string[] = all) {
  render(
    <Providers client={client} permissions={permissions} messages={octoMessages.en}>
      <ToastProvider>{page}</ToastProvider>
    </Providers>,
  );
}

const product = { id: "p1", name: "Castle tour", supplierId: "sup-p1", timeZone: "Europe/Prague", defaultCurrency: "EUR", version: "v1", createdAt: "2026-12-01T10:00:00Z", updatedAt: "2026-12-01T10:00:00Z" };
const option = { id: "o1", name: "Morning", supplierId: "DEFAULT", productId: "p1", isDefault: true, version: "v1", createdAt: "2026-12-01T10:00:00Z", updatedAt: "2026-12-01T10:00:00Z" };
const unit = { id: "u1", name: "Adult", supplierId: "adult", productOptionId: "o1", type: "ADULT", version: "v1", createdAt: "2026-12-01T10:00:00Z", updatedAt: "2026-12-01T10:00:00Z" };
const slot = (id: string, start: string, status: string, vacancies: number | null) => ({
  id,
  productOptionId: "o1",
  supplierId: start,
  localDateTimeStart: start,
  localDateTimeEnd: null,
  localDate: start.slice(0, 10),
  status,
  vacancies,
  capacity: 20,
  available: status === "AVAILABLE",
  version: "v1",
  createdAt: "2026-12-01T10:00:00Z",
  updatedAt: "2026-12-01T10:00:00Z",
});

describe("the products page", () => {
  it("lists the products and syncs them from the supplier, showing the counts", async () => {
    let synced = false;
    const { client, calls } = fakeClient({
      "GET /api/v1/products": list(synced ? [product] : []),
      "POST /api/v1/products/actions/sync": () => {
        synced = true;
        return { added: 1, updated: 0, removed: 0 };
      },
    });
    show(client, <ProductPage />);
    const buttons = await screen.findAllByRole("button", { name: "Sync from the supplier" });
    fireEvent.click(buttons[0]!);
    expect(await screen.findByText("Synced: 1 added, 0 updated, 0 removed.")).toBeTruthy();
    expect(calls.filter((c) => c.method === "POST" && c.path === "/api/v1/products/actions/sync")).toHaveLength(1);
  });

  it("shows no sync button to a person without the permission", async () => {
    const { client } = fakeClient({ "GET /api/v1/products": list([product]) });
    show(client, <ProductPage />, ["Octo.Products.Read"]);
    expect(await screen.findByRole("link", { name: "Castle tour" })).toBeTruthy();
    expect(screen.queryByRole("button", { name: "Sync from the supplier" })).toBeNull();
  });

  it("shows a refused sync as the supplier's problem", async () => {
    const refused = new ApiError({ type: "urn:eolent:error:Octo.Supplier.Failed", title: "The supplier did not do it", status: 409, code: "Octo.Supplier.Failed", traceId: "t1", detail: "The supplier answered FORBIDDEN: bad key" } as never);
    const { client } = fakeClient({
      "GET /api/v1/products": list([product]),
      "POST /api/v1/products/actions/sync": () => {
        throw refused;
      },
    });
    show(client, <ProductPage />);
    fireEvent.click((await screen.findAllByRole("button", { name: "Sync from the supplier" }))[0]!);
    expect(await screen.findByText(/FORBIDDEN/)).toBeTruthy();
  });

  it("shows a product with its options and each option's units, read only", async () => {
    const { client } = fakeClient({
      "GET /api/v1/products": list([product]),
      "GET /api/v1/products/{productId}": () => product,
      "GET /api/v1/productoptions": list([option]),
      "GET /api/v1/productunits": list([unit]),
    });
    show(client, <ProductPage />);
    fireEvent.click(await screen.findByRole("link", { name: "Castle tour" }));
    const record = await screen.findByRole("region", { name: "Castle tour" });
    expect(within(record).queryByRole("button", { name: "Edit" })).toBeNull();
    expect(await within(record).findByRole("link", { name: "Morning" })).toBeTruthy();
    const units = await within(record).findByRole("list", { name: "Product units" });
    expect(units.textContent).toContain("Adult (ADULT)");
  });
});

describe("the availability of an option", () => {
  const answers = (slots: () => readonly unknown[]) => ({
    "GET /api/v1/productoptions": list([option]),
    "GET /api/v1/productoptions/{productoptionId}": () => option,
    "GET /api/v1/products/{productId}": () => product,
    "GET /api/v1/productunits": list([unit]),
    "GET /api/v1/availabilityslots": () => ({ items: slots(), nextCursor: null }),
  });

  it("shows the option's slots in order with their state and vacancies, and refreshes them", async () => {
    let refreshed = false;
    const { client, calls } = fakeClient({
      ...answers(() => (refreshed ? [slot("s2", "2026-12-18T09:00:00+01:00", "SOLD_OUT", null), slot("s1", "2026-12-17T09:00:00+01:00", "AVAILABLE", 12)] : [])),
      "POST /api/v1/productoptions/{productoptionId}/actions/refresh-availability": () => {
        refreshed = true;
        return { slots: 2 };
      },
    });
    show(client, <ProductOptionPage />);
    fireEvent.click(await screen.findByRole("link", { name: "Morning" }));
    fireEvent.click(await screen.findByRole("button", { name: "Refresh availability" }));
    const table = await screen.findByRole("table", { name: "Availability slots" });
    const rows = within(table).getAllByRole("row").slice(1);
    expect(rows.map((r) => within(r).getAllByRole("cell")[0]!.textContent)).toEqual(["2026-12-17T09:00:00+01:00", "2026-12-18T09:00:00+01:00"]);
    expect(rows[0]!.textContent).toContain("AVAILABLE");
    expect(rows[0]!.textContent).toContain("12");
    // A sold-out slot offers no booking.
    expect(within(rows[0]!).queryByRole("button", { name: "Book" })).toBeTruthy();
    expect(within(rows[1]!).queryByRole("button", { name: "Book" })).toBeNull();
    const refresh = calls.find((c) => c.method === "POST");
    expect((refresh?.options as { path: unknown }).path).toEqual({ productoptionId: "o1" });
  });

  it("books a slot with its unit items", async () => {
    const { client, calls } = fakeClient({
      ...answers(() => [slot("s1", "2026-12-17T09:00:00+01:00", "AVAILABLE", 12)]),
      "POST /api/v1/bookings": () => ({ id: "b1" }),
      "POST /api/v1/bookingunititems": () => ({ id: "i1" }),
    });
    show(client, <ProductOptionPage />);
    fireEvent.click(await screen.findByRole("link", { name: "Morning" }));
    fireEvent.click(await screen.findByRole("button", { name: "Book" }));
    fireEvent.change(await screen.findByLabelText("Adult: how many"), { target: { value: "2" } });
    fireEvent.click(screen.getByRole("button", { name: "Create" }));
    expect(await screen.findByRole("link", { name: "Open the booking" })).toBeTruthy();
    const created = calls.find((c) => c.method === "POST" && c.path === "/api/v1/bookings");
    expect((created?.options as { body: unknown }).body).toEqual({ availabilitySlotId: "s1", resellerReference: null });
    expect(calls.filter((c) => c.path === "/api/v1/bookingunititems")).toHaveLength(2);
  });

  it("turns quantities into one unit item per person", () => {
    expect(unitItemsOf([{ id: "a" }, { id: "c" }], { "unit-a": "2", "unit-c": "1" })).toEqual(["a", "a", "c"]);
    expect(unitItemsOf([{ id: "a" }], { "unit-a": "" })).toEqual([]);
  });
});

describe("the bookings page", () => {
  const booking = (status: string, extra: Record<string, unknown> = {}) => ({
    id: "b1",
    uuid: "0192f0a0-0000-7000-8000-000000000001",
    resellerReference: "R-1",
    availabilitySlotId: "s1",
    status,
    supplierStatus: null,
    supplierReference: null,
    utcExpiresAt: null,
    lastError: null,
    contactFullName: null,
    contactEmailAddress: null,
    readBackAttempts: null,
    nextReadBackAt: null,
    version: "v1",
    createdAt: "2026-12-01T10:00:00Z",
    updatedAt: "2026-12-01T10:00:00Z",
    ...extra,
  });

  const open = async (record: Record<string, unknown>, more: Parameters<typeof fakeClient>[0] = {}) => {
    const fake = fakeClient({
      "GET /api/v1/bookings": list([record]),
      "GET /api/v1/bookings/{bookingId}": () => record,
      "GET /api/v1/availabilityslots/{availabilityslotId}": () => slot("s1", "2026-12-17T09:00:00+01:00", "AVAILABLE", 3),
      "GET /api/v1/bookingunititems": list([]),
      ...more,
    });
    show(fake.client, <BookingPage />);
    fireEvent.click(await screen.findByRole("link", { name: "R-1" }));
    const region = await screen.findByRole("region", { name: /^R-1/ });
    return { ...fake, region };
  };

  const labels = { reserve: "Reserve", extend: "Extend hold", "read-back": "Read back", cancel: "Cancel booking", "mark-failed": "Mark failed" } as const;

  it.each(["Draft", "OnHold", "Confirmed", "Cancelled", "Expired", "Failed", "Unknown"])("offers exactly the actions of a booking in %s", async (status) => {
    const { region } = await open(booking(status));
    const offered = bookingActionsOf(status);
    for (const [action, label] of Object.entries(labels)) {
      expect(within(region).queryByRole("button", { name: label }) !== null, `${status}: ${label}`).toBe(offered.includes(action as keyof typeof labels));
    }
    // Confirm takes the contact, so it is a form of its own, offered only on hold.
    expect(within(region).queryByRole("button", { name: "Confirm" }) !== null).toBe(status === "OnHold");
  });

  it("offers nothing that sends POST /bookings again for a booking in Unknown", () => {
    expect(bookingActionsOf("Unknown")).toEqual(["read-back", "mark-failed"]);
    expect(bookingActionsOf("Failed")).toEqual([]);
    expect(bookingActionsOf("something else")).toEqual([]);
  });

  it("shows the state, the supplier's answer and the last error", async () => {
    const { region } = await open(booking("Unknown", { supplierStatus: "ON_HOLD", supplierReference: "SUP-7", lastError: "NO_ANSWER: the supplier did not answer." }));
    expect(within(region).getAllByText("Unknown").length).toBeGreaterThan(0);
    expect(within(region).getByText("SUP-7")).toBeTruthy();
    expect(within(region).getByText("NO_ANSWER: the supplier did not answer.")).toBeTruthy();
  });

  it("reserves a draft", async () => {
    const { region, calls } = await open(booking("Draft"), { "POST /api/v1/bookings/{bookingId}/actions/reserve": () => booking("OnHold") });
    fireEvent.click(within(region).getByRole("button", { name: "Reserve" }));
    await waitFor(() => {
      expect(calls.some((c) => c.method === "POST" && c.path === "/api/v1/bookings/{bookingId}/actions/reserve")).toBe(true);
    });
  });

  it("confirms a booking on hold with the contact's name and e-mail, and shows the supplier's refusal", async () => {
    const refused = new ApiError({ type: "urn:eolent:error:Octo.Supplier.Failed", title: "The supplier did not do it", status: 409, code: "Octo.Supplier.Failed", traceId: "t1", detail: "The supplier answered INVALID_BOOKING_UUID: expired" } as never);
    const { region, calls } = await open(booking("OnHold"), {
      "POST /api/v1/bookings/{bookingId}/actions/confirm": () => {
        throw refused;
      },
    });
    fireEvent.change(within(region).getByLabelText(/Contact's name/), { target: { value: "Jane Doe" } });
    fireEvent.change(within(region).getByLabelText(/Contact's e-mail/), { target: { value: "jane@example.test" } });
    fireEvent.click(within(region).getByRole("button", { name: "Confirm" }));
    expect(await within(region).findByText(/INVALID_BOOKING_UUID/)).toBeTruthy();
    const confirm = calls.find((c) => c.path === "/api/v1/bookings/{bookingId}/actions/confirm");
    expect((confirm?.options as { body: unknown }).body).toEqual({ fullName: "Jane Doe", emailAddress: "jane@example.test" });
  });

  it("shows a refused action's problem", async () => {
    const refused = new ApiError({ type: "urn:eolent:error:Octo.Supplier.Failed", title: "The supplier did not do it", status: 409, code: "Octo.Supplier.Failed", traceId: "t1", detail: "The supplier answered UNPROCESSABLE_ENTITY: too late" } as never);
    const { region } = await open(booking("Confirmed"), {
      "POST /api/v1/bookings/{bookingId}/actions/read-back": () => {
        throw refused;
      },
    });
    fireEvent.click(within(region).getByRole("button", { name: "Read back" }));
    expect(await screen.findByText(/UNPROCESSABLE_ENTITY/)).toBeTruthy();
  });
});
