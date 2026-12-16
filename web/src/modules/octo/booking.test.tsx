// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { ApiError } from "@eolent/api-client";
import { Providers, fakeClient as fakeClientOf, stubDialogs } from "../../test-support.tsx";
import { BookingPage } from "./booking.tsx";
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
  id: "r1",
  resellerReference: "Sample resellerReference",
  availabilitySlotId: "11111111-1111-4111-8111-111111111111",
  version: "v1",
  createdAt: "2026-11-26T10:00:00Z",
  updatedAt: "2026-11-26T10:00:00Z",
};
const readAndCreate = ["Octo.Bookings.Read", "Octo.Bookings.Create", "Octo.AvailabilitySlots.Read"];
const list = (items: readonly unknown[]) => () => ({ items, nextCursor: null });

/** The answers of the pickers of this page: what they search and read by id. */
const pickerAnswers = {
  "GET /api/v1/availabilityslots": list([{ id: "11111111-1111-4111-8111-111111111111", localDateTimeStart: "Sample localDateTimeStart" }]),
  "GET /api/v1/availabilityslots/{availabilityslotId}": () => ({ id: "11111111-1111-4111-8111-111111111111", localDateTimeStart: "Sample localDateTimeStart" }),
};
const fakeClient = (answers: Parameters<typeof fakeClientOf>[0]) => fakeClientOf({ ...pickerAnswers, ...answers });

function page(client: ReturnType<typeof fakeClient>["client"], permissions: readonly string[]) {
  render(
    <Providers client={client} permissions={permissions} messages={octoMessages.en}>
      <BookingPage />
    </Providers>,
  );
}

describe("the Booking screens", () => {
  it("lists the bookings", async () => {
    const { client } = fakeClient({ "GET /api/v1/bookings": list([booking]) });
    page(client, readAndCreate);
    expect(await screen.findByRole("link", { name: "Sample resellerReference" })).toBeTruthy();
  });
  it("shows the availability slot of a row by its name, as a link to its page", async () => {
    const { client } = fakeClient({ "GET /api/v1/bookings": list([booking]) });
    page(client, readAndCreate);
    await waitFor(() => {
      const links = screen.getAllByRole("link").filter((l) => l.getAttribute("href") === "/availability-slots/11111111-1111-4111-8111-111111111111");
      expect(links.length).toBeGreaterThan(0);
      expect(links.every((l) => l.textContent === "Sample localDateTimeStart")).toBe(true);
    });
  });

  it("shows the availability slot of the open record by its name, as a link to its page", async () => {
    const { client } = fakeClient({
      "GET /api/v1/bookings": list([booking]),
      "GET /api/v1/bookings/{bookingId}": () => booking,
    });
    page(client, readAndCreate);
    fireEvent.click(await screen.findByRole("link", { name: "Sample resellerReference" }));
    const record = await screen.findByRole("region", { name: /^Sample resellerReference/ });
    const link = [...record.querySelectorAll("a")].find((a) => a.getAttribute("href") === "/availability-slots/11111111-1111-4111-8111-111111111111");
    expect(link?.textContent).toBe("Sample localDateTimeStart");
  });

  it("reads no availability slot for a person who may not read them, and shows the id", async () => {
    const { client, calls } = fakeClient({ "GET /api/v1/bookings": list([booking]) });
    page(client, readAndCreate.filter((p) => p !== "Octo.AvailabilitySlots.Read"));
    expect((await screen.findAllByText("11111111-1111-4111-8111-111111111111")).length).toBeGreaterThan(0);
    expect(calls.filter((c) => c.path === "/api/v1/availabilityslots/{availabilityslotId}")).toHaveLength(0);
  });

  it("sends nothing while a required field is empty, and says so under the field", async () => {
    const { client, calls } = fakeClient({ "GET /api/v1/bookings": list([]) });
    page(client, readAndCreate);
    fireEvent.click((await screen.findAllByRole("button", { name: "New booking" }))[0] as HTMLElement);
    fireEvent.click(screen.getByRole("button", { name: "Create" }));
    expect((await screen.findAllByText("This field is required.")).length).toBeGreaterThan(0);
    expect(fieldOf(/^Availability\ slot$/).getAttribute("aria-invalid")).toBe("true");
    expect(calls.filter((c) => c.method === "POST")).toHaveLength(0);
  });

  it("creates a booking with one Idempotency-Key, the numbers as numbers, and shows a field error of the backend", async () => {
    const refused = new ApiError({
      type: "urn:eolent:error:Eolent.Validation",
      title: "Refused",
      status: 422,
      code: "Eolent.Validation",
      traceId: "t1",
      errors: [{ pointer: "/resellerReference", code: "Eolent.Validation.Required", detail: "Reseller reference is required." }] as never,
    });
    let attempts = 0;
    const { client, calls } = fakeClient({
      "GET /api/v1/bookings": list([]),
      "POST /api/v1/bookings": () => {
        attempts += 1;
        if (attempts === 1) {
          throw refused;
        }
        return booking;
      },
      "GET /api/v1/bookings/{bookingId}": () => booking,
    });
    page(client, readAndCreate);
    fireEvent.click((await screen.findAllByRole("button", { name: "New booking" }))[0] as HTMLElement);
    fireEvent.change(await findField(/^Availability\ slot$/), { target: { value: "Sample" } });
    fireEvent.click(await screen.findByRole("option", { name: "Sample localDateTimeStart" }));
    fireEvent.change(fieldOf(/^Reseller\ reference/), { target: { value: "First" } });
    fireEvent.click(screen.getByRole("button", { name: "Create" }));
    expect(await screen.findByText("Reseller reference is required.")).toBeTruthy();
    fireEvent.change(fieldOf(/^Reseller\ reference/), { target: { value: "Hello" } });
    fireEvent.click(screen.getByRole("button", { name: "Create" }));
    await waitFor(() => {
      expect(calls.filter((c) => c.method === "POST")).toHaveLength(2);
    });
    const posts = calls.filter((c) => c.method === "POST");
    const first = posts[0]?.options as { body: Record<string, unknown>; headers: Record<string, string> };
    const second = posts[1]?.options as { headers: Record<string, string> };
    expect(first.body.availabilitySlotId).toBe("11111111-1111-4111-8111-111111111111");
    expect(first.headers["Idempotency-Key"]).toBeTruthy();
    expect(second.headers["Idempotency-Key"]).toBe(first.headers["Idempotency-Key"]);
  });

  it("offers no create button to a person who may only read", async () => {
    const { client } = fakeClient({ "GET /api/v1/bookings": list([booking]) });
    page(client, ["Octo.Bookings.Read"]);
    expect(await screen.findByRole("link", { name: "Sample resellerReference" })).toBeTruthy();
    expect(screen.queryByRole("button", { name: "New booking" })).toBeNull();
  });
});
