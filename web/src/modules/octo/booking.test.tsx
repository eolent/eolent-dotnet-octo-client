// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { ApiError } from "@eolent/api-client";
import { Providers, fakeClient as fakeClientOf, stubDialogs } from "../../test-support.tsx";
import { BookingPage } from "./booking.tsx";
import { actionsOf } from "./booking-actions.ts";
import { octoMessages } from "./index.ts";

afterEach(cleanup);
stubDialogs();

/** The field of a form or of the open record with this label: the grid's columns menu has a checkbox of the same name. */
const fieldOf = (label: RegExp): HTMLElement => {
  const found = screen.getAllByLabelText(label).find((element) => element.closest("table, details") === null);
  if (found === undefined) throw new Error(`no field ${String(label)}`);
  return found;
};
const findField = (label: RegExp): Promise<HTMLElement> => waitFor(() => fieldOf(label));

const booking = {
  id: "b1",
  resellerReference: "R-42",
  uuid: "0193f0c4-1111-7111-8111-111111111111",
  status: "Draft",
  supplierStatus: null as string | null,
  supplierReference: null as string | null,
  availabilitySlotId: "11111111-1111-4111-8111-111111111111",
  productOptionId: "33333333-3333-4333-8333-333333333333",
  availabilityId: "2026-12-20T09:00:00+01:00",
  supplierProductId: "prod-kayak",
  supplierOptionId: "DEFAULT",
  utcExpiresAt: null as string | null,
  fullName: null as string | null,
  emailAddress: null as string | null,
  lastError: null as string | null,
  readBackAttempts: 0,
  nextReadBackAt: null as string | null,
  version: "v1",
  createdAt: "2026-11-26T10:00:00Z",
  updatedAt: "2026-11-26T10:00:00Z",
};
type Booking = typeof booking;
const everything = [
  "Octo.Bookings.Read",
  "Octo.Bookings.Create",
  "Octo.Bookings.Reserve",
  "Octo.Bookings.Confirm",
  "Octo.Bookings.Extend",
  "Octo.Bookings.Cancel",
  "Octo.Bookings.ReadBack",
  "Octo.Bookings.MarkFailed",
  "Octo.AvailabilitySlots.Read",
];
const list = (items: readonly unknown[]) => () => ({ items, nextCursor: null });
const slot = { id: "11111111-1111-4111-8111-111111111111", supplierId: "2026-12-20T09:00:00+01:00", localDateTimeStart: "2026-12-20T09:00:00+01:00" };

/** The answers of a page whose open booking is `current()`; the pickers read slots. */
const fakeClient = (current: () => Booking, more: Parameters<typeof fakeClientOf>[0] = {}) =>
  fakeClientOf({
    "GET /api/v1/bookings": () => ({ items: [current()], nextCursor: null }),
    "GET /api/v1/bookings/{bookingId}": () => current(),
    "GET /api/v1/availabilityslots": list([slot]),
    "GET /api/v1/availabilityslots/{availabilityslotId}": () => slot,
    ...more,
  });

function page(client: ReturnType<typeof fakeClient>["client"], permissions: readonly string[]) {
  render(
    <Providers client={client} permissions={permissions} messages={octoMessages.en}>
      <BookingPage />
    </Providers>,
  );
}

/** Opens the booking from the list and waits for its section. */
async function open(name = "R-42"): Promise<HTMLElement> {
  fireEvent.click(await screen.findByRole("link", { name }));
  return screen.findByRole("region", { name: new RegExp(name) });
}

/** The labels of the action buttons of the open booking (the header's and the confirm form's). */
const actionLabels = ["Reserve", "Confirm", "Extend", "Cancel booking", "Read back", "Mark failed"];
const shownActions = (section: HTMLElement): string[] =>
  within(section)
    .queryAllByRole("button")
    .map((button) => button.textContent ?? "")
    .filter((label) => actionLabels.includes(label));

describe("the Bookings page", () => {
  it("lists the bookings with their state and the supplier's status and reference", async () => {
    const { client } = fakeClient(() => ({ ...booking, status: "Confirmed", supplierStatus: "CONFIRMED", supplierReference: "SUP-9" }));
    page(client, everything);
    expect(await screen.findByRole("link", { name: "R-42" })).toBeTruthy();
    expect(screen.getByText("Confirmed")).toBeTruthy();
    expect(screen.getByText("CONFIRMED")).toBeTruthy();
    expect(screen.getByText("SUP-9")).toBeTruthy();
  });

  it("names a booking without a reseller reference by its uuid", async () => {
    const { client } = fakeClient(() => ({ ...booking, resellerReference: null as unknown as string }));
    page(client, everything);
    expect(await screen.findByRole("link", { name: booking.uuid })).toBeTruthy();
  });

  it("creates a draft from a slot with only the slot and the reseller reference, with one Idempotency-Key", async () => {
    const { client, calls } = fakeClient(() => booking, { "POST /api/v1/bookings": () => booking });
    page(client, everything);
    fireEvent.click((await screen.findAllByRole("button", { name: "New booking" }))[0] as HTMLElement);
    fireEvent.change(await findField(/^Availability\ slot$/), { target: { value: "2026" } });
    fireEvent.click(await screen.findByRole("option", { name: slot.supplierId }));
    fireEvent.change(fieldOf(/^Reseller\ reference/), { target: { value: "R-43" } });
    expect(within(screen.getByRole("dialog")).queryByLabelText(/^Status/)).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Create" }));
    await waitFor(() => {
      expect(calls.filter((c) => c.method === "POST")).toHaveLength(1);
    });
    const post = calls.find((c) => c.method === "POST")?.options as { body: unknown; headers: Record<string, string> };
    expect(post.body).toEqual({ resellerReference: "R-43", availabilitySlotId: slot.id });
    expect(post.headers["Idempotency-Key"]).toBeTruthy();
  });

  it("offers in each state exactly the actions the state machine allows", async () => {
    const expected: Record<string, string[]> = {
      Draft: ["Reserve", "Read back"],
      OnHold: ["Extend", "Cancel booking", "Read back", "Confirm"],
      Confirmed: ["Cancel booking", "Read back"],
      Cancelled: ["Read back"],
      Expired: ["Read back"],
      Failed: ["Read back"],
      Unknown: ["Read back", "Mark failed"],
    };
    for (const [status, actions] of Object.entries(expected)) {
      const { client } = fakeClient(() => ({ ...booking, status }));
      page(client, everything);
      const section = await open();
      await waitFor(() => {
        expect(shownActions(section)).toEqual(actions);
      });
      cleanup();
    }
  });

  it("offers no action to a person who may only read", async () => {
    const { client } = fakeClient(() => ({ ...booking, status: "OnHold" }));
    page(client, ["Octo.Bookings.Read"]);
    const section = await open();
    expect(within(section).getByText("R-42")).toBeTruthy();
    expect(shownActions(section)).toEqual([]);
  });

  it("reserves a draft and shows the booking as the supplier holds it", async () => {
    let current: Booking = booking;
    const { client, calls } = fakeClient(() => current, {
      "POST /api/v1/bookings/{bookingId}/actions/reserve": () => {
        current = { ...booking, status: "OnHold", supplierStatus: "ON_HOLD", supplierReference: "SUP-1", version: "v2" };
        return current;
      },
    });
    page(client, everything);
    const section = await open();
    fireEvent.click(within(section).getByRole("button", { name: "Reserve" }));
    expect(await within(section).findByText("SUP-1")).toBeTruthy();
    expect((calls.find((c) => c.method === "POST")?.options as { path: unknown }).path).toEqual({ bookingId: "b1" });
    await waitFor(() => {
      expect(shownActions(section)).toEqual(["Extend", "Cancel booking", "Read back", "Confirm"]);
    });
  });

  it("shows the supplier's error when an action answers 409, and the lastError it recorded", async () => {
    let current: Booking = { ...booking, status: "OnHold" };
    const { client } = fakeClient(() => current, {
      "POST /api/v1/bookings/{bookingId}/actions/extend": () => {
        current = { ...current, lastError: "UNPROCESSABLE_ENTITY: the hold cannot be extended", version: "v2" };
        throw new ApiError({
          type: "urn:eolent:error:Octo.Supplier.Refused",
          title: "The supplier refused the call.",
          status: 409,
          code: "Octo.Supplier.Refused",
          detail: "UNPROCESSABLE_ENTITY: the hold cannot be extended",
          traceId: "t1",
        });
      },
    });
    page(client, everything);
    const section = await open();
    fireEvent.click(within(section).getByRole("button", { name: "Extend" }));
    // The refusal (its title and the supplier's code in the detail), and the booking read again with lastError; the state stays.
    expect(await screen.findByText("The supplier refused the call.")).toBeTruthy();
    await waitFor(() => {
      expect(within(section).getAllByText(/UNPROCESSABLE_ENTITY: the hold cannot be extended/).length).toBeGreaterThan(0);
    });
    expect(shownActions(section)).toContain("Extend");
  });

  it("confirms a hold with the contact's name and e-mail address", async () => {
    let current: Booking = { ...booking, status: "OnHold" };
    const { client, calls } = fakeClient(() => current, {
      "POST /api/v1/bookings/{bookingId}/actions/confirm": () => {
        current = { ...current, status: "Confirmed", supplierStatus: "CONFIRMED", fullName: "Ada Lovelace", emailAddress: "ada@example.com", version: "v2" };
        return current;
      },
    });
    page(client, everything);
    const section = await open();
    const form = await within(section).findByRole("region", { name: "Confirm the booking" });
    fireEvent.click(within(form).getByRole("button", { name: "Confirm" }));
    expect((await within(form).findAllByText("This field is required.")).length).toBe(2);
    expect(calls.filter((c) => c.method === "POST")).toHaveLength(0);
    fireEvent.change(within(form).getByLabelText(/^Full name/), { target: { value: "Ada Lovelace" } });
    fireEvent.change(within(form).getByLabelText(/^Email address/), { target: { value: "ada@example.com" } });
    fireEvent.click(within(form).getByRole("button", { name: "Confirm" }));
    await waitFor(() => {
      expect(shownActions(section)).toEqual(["Cancel booking", "Read back"]);
    });
    expect((calls.find((c) => c.method === "POST")?.options as { body: unknown }).body).toEqual({ fullName: "Ada Lovelace", emailAddress: "ada@example.com" });
  });

  it("asks before it cancels, then cancels at the supplier", async () => {
    let current: Booking = { ...booking, status: "Confirmed" };
    const { client, calls } = fakeClient(() => current, {
      "POST /api/v1/bookings/{bookingId}/actions/cancel": () => {
        current = { ...current, status: "Cancelled", supplierStatus: "CANCELLED", version: "v2" };
        return current;
      },
    });
    page(client, everything);
    const section = await open();
    fireEvent.click(within(section).getByRole("button", { name: "Cancel booking" }));
    expect(calls.filter((c) => c.method === "POST")).toHaveLength(0);
    const dialog = await screen.findByRole("dialog");
    fireEvent.click(within(dialog).getByRole("button", { name: "Cancel booking" }));
    await waitFor(() => {
      expect(shownActions(section)).toEqual(["Read back"]);
    });
    expect((calls.find((c) => c.method === "POST")?.options as { body: unknown }).body).toEqual({ reason: null });
  });
});

describe("the actions of a booking's state", () => {
  it("follows the backend's state machine", () => {
    expect(actionsOf("Draft")).toEqual(["reserve", "read-back"]);
    expect(actionsOf("OnHold")).toEqual(["confirm", "extend", "cancel", "read-back"]);
    expect(actionsOf("Confirmed")).toEqual(["cancel", "read-back"]);
    expect(actionsOf("Unknown")).toEqual(["read-back", "mark-failed"]);
    for (const status of ["Cancelled", "Expired", "Failed"]) {
      expect(actionsOf(status)).toEqual(["read-back"]);
    }
  });
});
