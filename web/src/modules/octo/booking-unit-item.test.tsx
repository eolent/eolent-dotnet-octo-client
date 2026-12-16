// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { ApiError } from "@eolent/api-client";
import { Providers, fakeClient as fakeClientOf, stubDialogs } from "../../test-support.tsx";
import { BookingUnitItemPage } from "./booking-unit-item.tsx";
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

const bookingUnitItem = {
  id: "r1",
  supplierUnitId: "Sample supplierUnitId",
  bookingId: "11111111-1111-4111-8111-111111111111",
  productUnitId: "11111111-1111-4111-8111-111111111111",
  version: "v1",
  createdAt: "2026-11-26T10:00:00Z",
  updatedAt: "2026-11-26T10:00:00Z",
};
const readAndCreate = ["Octo.BookingUnitItems.Read", "Octo.BookingUnitItems.Create", "Octo.Bookings.Read", "Octo.ProductUnits.Read"];
const list = (items: readonly unknown[]) => () => ({ items, nextCursor: null });

/** The answers of the pickers of this page: what they search and read by id. */
const pickerAnswers = {
  "GET /api/v1/bookings": list([{ id: "11111111-1111-4111-8111-111111111111", resellerReference: "Sample resellerReference" }]),
  "GET /api/v1/bookings/{bookingId}": () => ({ id: "11111111-1111-4111-8111-111111111111", resellerReference: "Sample resellerReference" }),
  "GET /api/v1/productunits": list([{ id: "11111111-1111-4111-8111-111111111111", supplierId: "Sample supplierId" }]),
  "GET /api/v1/productunits/{productunitId}": () => ({ id: "11111111-1111-4111-8111-111111111111", supplierId: "Sample supplierId" }),
};
const fakeClient = (answers: Parameters<typeof fakeClientOf>[0]) => fakeClientOf({ ...pickerAnswers, ...answers });

function page(client: ReturnType<typeof fakeClient>["client"], permissions: readonly string[]) {
  render(
    <Providers client={client} permissions={permissions} messages={octoMessages.en}>
      <BookingUnitItemPage />
    </Providers>,
  );
}

describe("the BookingUnitItem screens", () => {
  it("lists the booking unit items", async () => {
    const { client } = fakeClient({ "GET /api/v1/bookingunititems": list([bookingUnitItem]) });
    page(client, readAndCreate);
    expect(await screen.findByRole("link", { name: "Sample supplierUnitId" })).toBeTruthy();
  });
  it("shows the booking of a row by its name, as a link to its page", async () => {
    const { client } = fakeClient({ "GET /api/v1/bookingunititems": list([bookingUnitItem]) });
    page(client, readAndCreate);
    await waitFor(() => {
      const links = screen.getAllByRole("link").filter((l) => l.getAttribute("href") === "/bookings/11111111-1111-4111-8111-111111111111");
      expect(links.length).toBeGreaterThan(0);
      expect(links.every((l) => l.textContent === "Sample resellerReference")).toBe(true);
    });
  });

  it("shows the booking of the open record by its name, as a link to its page", async () => {
    const { client } = fakeClient({
      "GET /api/v1/bookingunititems": list([bookingUnitItem]),
      "GET /api/v1/bookingunititems/{bookingunititemId}": () => bookingUnitItem,
    });
    page(client, readAndCreate);
    fireEvent.click(await screen.findByRole("link", { name: "Sample supplierUnitId" }));
    const record = await screen.findByRole("region", { name: "Sample supplierUnitId" });
    const link = [...record.querySelectorAll("a")].find((a) => a.getAttribute("href") === "/bookings/11111111-1111-4111-8111-111111111111");
    expect(link?.textContent).toBe("Sample resellerReference");
  });

  it("reads no booking for a person who may not read them, and shows the id", async () => {
    const { client, calls } = fakeClient({ "GET /api/v1/bookingunititems": list([bookingUnitItem]) });
    page(client, readAndCreate.filter((p) => p !== "Octo.Bookings.Read"));
    expect((await screen.findAllByText("11111111-1111-4111-8111-111111111111")).length).toBeGreaterThan(0);
    expect(calls.filter((c) => c.path === "/api/v1/bookings/{bookingId}")).toHaveLength(0);
  });

  it("shows the product unit of a row by its name, as a link to its page", async () => {
    const { client } = fakeClient({ "GET /api/v1/bookingunititems": list([bookingUnitItem]) });
    page(client, readAndCreate);
    await waitFor(() => {
      const links = screen.getAllByRole("link").filter((l) => l.getAttribute("href") === "/product-units/11111111-1111-4111-8111-111111111111");
      expect(links.length).toBeGreaterThan(0);
      expect(links.every((l) => l.textContent === "Sample supplierId")).toBe(true);
    });
  });

  it("shows the product unit of the open record by its name, as a link to its page", async () => {
    const { client } = fakeClient({
      "GET /api/v1/bookingunititems": list([bookingUnitItem]),
      "GET /api/v1/bookingunititems/{bookingunititemId}": () => bookingUnitItem,
    });
    page(client, readAndCreate);
    fireEvent.click(await screen.findByRole("link", { name: "Sample supplierUnitId" }));
    const record = await screen.findByRole("region", { name: "Sample supplierUnitId" });
    const link = [...record.querySelectorAll("a")].find((a) => a.getAttribute("href") === "/product-units/11111111-1111-4111-8111-111111111111");
    expect(link?.textContent).toBe("Sample supplierId");
  });

  it("reads no product unit for a person who may not read them, and shows the id", async () => {
    const { client, calls } = fakeClient({ "GET /api/v1/bookingunititems": list([bookingUnitItem]) });
    page(client, readAndCreate.filter((p) => p !== "Octo.ProductUnits.Read"));
    expect((await screen.findAllByText("11111111-1111-4111-8111-111111111111")).length).toBeGreaterThan(0);
    expect(calls.filter((c) => c.path === "/api/v1/productunits/{productunitId}")).toHaveLength(0);
  });

  it("sends nothing while a required field is empty, and says so under the field", async () => {
    const { client, calls } = fakeClient({ "GET /api/v1/bookingunititems": list([]) });
    page(client, readAndCreate);
    fireEvent.click((await screen.findAllByRole("button", { name: "New booking unit item" }))[0] as HTMLElement);
    fireEvent.click(screen.getByRole("button", { name: "Create" }));
    expect((await screen.findAllByText("This field is required.")).length).toBeGreaterThan(0);
    expect(fieldOf(/^Booking$/).getAttribute("aria-invalid")).toBe("true");
    expect(calls.filter((c) => c.method === "POST")).toHaveLength(0);
  });

  it("creates a booking unit item with one Idempotency-Key, the numbers as numbers, and shows a field error of the backend", async () => {
    const refused = new ApiError({
      type: "urn:eolent:error:Eolent.Validation",
      title: "Refused",
      status: 422,
      code: "Eolent.Validation",
      traceId: "t1",
      errors: [{ pointer: "/productUnitId", code: "Octo.BookingUnitItem.WrongOption", detail: "The unit is not one of the booking's option." }] as never,
    });
    let attempts = 0;
    const { client, calls } = fakeClient({
      "GET /api/v1/bookingunititems": list([]),
      "POST /api/v1/bookingunititems": () => {
        attempts += 1;
        if (attempts === 1) {
          throw refused;
        }
        return bookingUnitItem;
      },
      "GET /api/v1/bookingunititems/{bookingunititemId}": () => bookingUnitItem,
    });
    page(client, readAndCreate);
    fireEvent.click((await screen.findAllByRole("button", { name: "New booking unit item" }))[0] as HTMLElement);
    fireEvent.change(await findField(/^Booking$/), { target: { value: "Sample" } });
    fireEvent.click(await screen.findByRole("option", { name: "Sample resellerReference" }));
    fireEvent.change(await findField(/^Product\ unit$/), { target: { value: "Sample" } });
    fireEvent.click(await screen.findByRole("option", { name: "Sample supplierId" }));
    expect(screen.queryByLabelText(/^Supplier\ unit\ id/)).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Create" }));
    expect(await screen.findByText("The unit is not one of the booking's option.")).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "Create" }));
    await waitFor(() => {
      expect(calls.filter((c) => c.method === "POST")).toHaveLength(2);
    });
    const posts = calls.filter((c) => c.method === "POST");
    const first = posts[0]?.options as { body: Record<string, unknown>; headers: Record<string, string> };
    const second = posts[1]?.options as { headers: Record<string, string> };
    expect(first.body.bookingId).toBe("11111111-1111-4111-8111-111111111111");
    expect(first.body).toEqual({ bookingId: "11111111-1111-4111-8111-111111111111", productUnitId: "11111111-1111-4111-8111-111111111111" });
    expect(first.headers["Idempotency-Key"]).toBeTruthy();
    expect(second.headers["Idempotency-Key"]).toBe(first.headers["Idempotency-Key"]);
  });

  it("offers no create button to a person who may only read", async () => {
    const { client } = fakeClient({ "GET /api/v1/bookingunititems": list([bookingUnitItem]) });
    page(client, ["Octo.BookingUnitItems.Read"]);
    expect(await screen.findByRole("link", { name: "Sample supplierUnitId" })).toBeTruthy();
    expect(screen.queryByRole("button", { name: "New booking unit item" })).toBeNull();
  });

  it("removes a booking unit item after a question, with the version that was read, and offers the button only to a person who may", async () => {
    const { client, calls } = fakeClient({
      "GET /api/v1/bookingunititems": list([bookingUnitItem]),
      "GET /api/v1/bookingunititems/{bookingunititemId}": () => bookingUnitItem,
      "DELETE /api/v1/bookingunititems/{bookingunititemId}": () => undefined,
    });
    page(client, ["Octo.BookingUnitItems.Read", "Octo.BookingUnitItems.Delete"]);
    fireEvent.click(await screen.findByRole("link", { name: "Sample supplierUnitId" }));
    fireEvent.click(await screen.findByRole("button", { name: "Remove" }));
    expect(calls.some((c) => c.method === "DELETE")).toBe(false);
    fireEvent.click(await screen.findByRole("button", { name: "Remove booking unit item" }));
    await waitFor(() => {
      expect(calls.some((c) => c.method === "DELETE")).toBe(true);
    });
    const removal = calls.find((c) => c.method === "DELETE")?.options as { path: Record<string, string>; headers: Record<string, string> };
    expect(removal.path).toEqual({ bookingunititemId: "r1" });
    expect(removal.headers["If-Match"]).toBe('"v1"');
  });

  it("shows no Remove button to a person without the permission", async () => {
    const { client } = fakeClient({
      "GET /api/v1/bookingunititems": list([bookingUnitItem]),
      "GET /api/v1/bookingunititems/{bookingunititemId}": () => bookingUnitItem,
    });
    page(client, readAndCreate);
    fireEvent.click(await screen.findByRole("link", { name: "Sample supplierUnitId" }));
    expect(await screen.findByRole("heading", { level: 2, name: "Sample supplierUnitId" })).toBeTruthy();
    expect(screen.queryByRole("button", { name: "Remove" })).toBeNull();
  });
});
