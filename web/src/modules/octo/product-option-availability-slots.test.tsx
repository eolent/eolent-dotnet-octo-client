// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { ApiError } from "@eolent/api-client";
import { Providers, fakeClient, stubDialogs } from "../../test-support.tsx";
import { ProductOptionAvailabilitySlots, bookable, slotsInWindow, todayOf } from "./product-option-availability-slots.tsx";
import type { SlotRow } from "./product-option-availability-slots.tsx";
import { octoMessages } from "./index.ts";

afterEach(cleanup);
stubDialogs();

const day = (offset: number): string => {
  const date = new Date();
  date.setDate(date.getDate() + offset);
  return todayOf(date);
};
const slot = (id: string, date: string, time: string, status: string, available: boolean | null, vacancies: number | null): SlotRow => ({
  id,
  productOptionId: "o1",
  supplierId: `${date}T${time}:00+01:00`,
  localDate: date,
  localDateTimeStart: `${date}T${time}:00+01:00`,
  localDateTimeEnd: `${date}T${time.replace(/^(\d\d)/, (h) => String(Number(h) + 1).padStart(2, "0"))}:00+01:00`,
  allDay: false,
  available,
  status,
  vacancies,
  capacity: 10,
  version: "v1",
  createdAt: "2026-11-26T10:00:00Z",
  updatedAt: "2026-11-26T10:00:00Z",
});
const yesterday = slot("s0", day(-1), "09:00", "AVAILABLE", true, 5);
const laterToday = slot("s2", day(0), "15:00", "SOLD_OUT", false, 0);
const earlierToday = slot("s1", day(0), "09:00", "AVAILABLE", true, 7);
const tomorrow = slot("s3", day(1), "09:00", "LIMITED", null, 2);
const units = [
  { id: "u1", productOptionId: "o1", supplierId: "adult", type: "ADULT", internalName: "Adult", reference: null, version: "v1", createdAt: "x", updatedAt: "x" },
  { id: "u2", productOptionId: "o1", supplierId: "child", type: "CHILD", internalName: "Child", reference: null, version: "v1", createdAt: "x", updatedAt: "x" },
];
const page = (items: readonly unknown[]) => () => ({ items, nextCursor: null });
const answers = {
  "GET /api/v1/availabilityslots": page([tomorrow, laterToday, yesterday, earlierToday]),
  "GET /api/v1/productunits": page(units),
};
const reader = ["Octo.AvailabilitySlots.Read"];

function section(client: ReturnType<typeof fakeClient>["client"], permissions: readonly string[]) {
  render(
    <Providers client={client} permissions={permissions} messages={octoMessages.en}>
      <ProductOptionAvailabilitySlots productOptionId="o1" />
    </Providers>,
  );
}

const rowsOf = async (): Promise<string[]> => {
  const table = await screen.findByRole("table", { name: "Availability slots" });
  return within(table)
    .getAllByRole("row")
    .slice(1)
    .map((row) => (row.textContent ?? "").slice(0, 25));
};

describe("the availability of an option", () => {
  it("keeps the slots from today on, in the order they start", () => {
    expect(slotsInWindow([tomorrow, laterToday, yesterday, earlierToday], day(0)).map((s) => s.id)).toEqual(["s1", "s2", "s3"]);
  });

  it("books only a slot the supplier says has room", () => {
    expect(bookable(earlierToday)).toBe(true);
    expect(bookable(laterToday)).toBe(false);
    expect(bookable(tomorrow)).toBe(true);
    expect(bookable({ ...tomorrow, status: "CLOSED" })).toBe(false);
  });

  it("shows the option's slots in the window with their status and vacancies, and reads only this option's", async () => {
    const { client, calls } = fakeClient(answers);
    section(client, reader);
    expect(await rowsOf()).toEqual([earlierToday, laterToday, tomorrow].map((s) => (s.localDateTimeStart + s.localDateTimeEnd).slice(0, 25)));
    expect(screen.getByText("SOLD_OUT")).toBeTruthy();
    expect(screen.queryByText(yesterday.localDateTimeStart)).toBeNull();
    const read = calls.find((c) => c.path === "/api/v1/availabilityslots")?.options as { filter: Record<string, string> };
    expect(read.filter).toEqual({ productOptionId: "o1" });
  });

  it("offers no refresh and no booking to a person who may only read", async () => {
    const { client } = fakeClient(answers);
    section(client, reader);
    await rowsOf();
    expect(screen.queryByRole("button", { name: "Refresh availability" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Book" })).toBeNull();
  });

  it("refreshes the window, says how many slots it has and reads the slots again", async () => {
    const { client, calls } = fakeClient({ ...answers, "POST /api/v1/productoptions/{productoptionId}/actions/refresh-availability": () => ({ slots: 3 }) });
    section(client, [...reader, "Octo.AvailabilitySlots.Refresh"]);
    await rowsOf();
    fireEvent.change(screen.getByLabelText("Days from today"), { target: { value: "7" } });
    fireEvent.click(screen.getByRole("button", { name: "Refresh availability" }));
    expect(await screen.findByText("3 slots in the window.")).toBeTruthy();
    const post = calls.find((c) => c.method === "POST")?.options as { path: Record<string, string>; body: unknown };
    expect(post.path).toEqual({ productoptionId: "o1" });
    expect(post.body).toEqual({ days: 7 });
    await waitFor(() => {
      expect(calls.filter((c) => c.path === "/api/v1/availabilityslots")).toHaveLength(2);
    });
  });

  it("refreshes with the setting's window when no days are given, and shows the supplier's refusal", async () => {
    const { client, calls } = fakeClient({
      ...answers,
      "POST /api/v1/productoptions/{productoptionId}/actions/refresh-availability": () => {
        throw new ApiError({ type: "urn:x", title: "The supplier refused the call.", status: 409, code: "Octo.Supplier.Refused", detail: "BAD_REQUEST: optionId is not known", traceId: "t" });
      },
    });
    section(client, [...reader, "Octo.AvailabilitySlots.Refresh"]);
    await rowsOf();
    fireEvent.click(screen.getByRole("button", { name: "Refresh availability" }));
    expect(await screen.findByText(/optionId is not known/)).toBeTruthy();
    expect((calls.find((c) => c.method === "POST")?.options as { body: unknown }).body).toEqual({ days: null });
  });

  it("books a slot: a draft with a unit item per person, then a link to the booking", async () => {
    const { client, calls } = fakeClient({
      ...answers,
      "POST /api/v1/bookings": () => ({ id: "b1" }),
      "POST /api/v1/bookingunititems": () => ({ id: "i" }),
    });
    section(client, [...reader, "Octo.Bookings.Create", "Octo.BookingUnitItems.Create"]);
    await rowsOf();
    // Only the slots with room offer Book: not the sold-out one.
    expect(screen.getAllByRole("button", { name: /^Book / })).toHaveLength(2);
    fireEvent.click(screen.getByRole("button", { name: `Book ${earlierToday.localDateTimeStart}` }));
    fireEvent.change(await screen.findByLabelText("ADULT · Adult"), { target: { value: "2" } });
    fireEvent.change(screen.getByLabelText("CHILD · Child"), { target: { value: "1" } });
    fireEvent.change(screen.getByLabelText("Reseller reference"), { target: { value: "R-42" } });
    fireEvent.click(screen.getByRole("button", { name: "Create the draft" }));
    expect(await screen.findByRole("link", { name: "Open the booking" })).toBeTruthy();
    const posts = calls.filter((c) => c.method === "POST").map((c) => ({ path: c.path, body: (c.options as { body: unknown }).body }));
    expect(posts).toEqual([
      { path: "/api/v1/bookings", body: { availabilitySlotId: "s1", resellerReference: "R-42" } },
      { path: "/api/v1/bookingunititems", body: { bookingId: "b1", productUnitId: "u1" } },
      { path: "/api/v1/bookingunititems", body: { bookingId: "b1", productUnitId: "u1" } },
      { path: "/api/v1/bookingunititems", body: { bookingId: "b1", productUnitId: "u2" } },
    ]);
  });

  it("sends nothing for a booking without people", async () => {
    const { client, calls } = fakeClient(answers);
    section(client, [...reader, "Octo.Bookings.Create"]);
    await rowsOf();
    fireEvent.click(screen.getByRole("button", { name: `Book ${earlierToday.localDateTimeStart}` }));
    await screen.findByLabelText("ADULT · Adult");
    fireEvent.click(screen.getByRole("button", { name: "Create the draft" }));
    expect(await screen.findByText(/at least one unit/)).toBeTruthy();
    expect(calls.filter((c) => c.method === "POST")).toHaveLength(0);
  });
});
