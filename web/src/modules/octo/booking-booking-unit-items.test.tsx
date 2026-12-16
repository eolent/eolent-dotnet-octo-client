// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { Providers, fakeClient, stubDialogs } from "../../test-support.tsx";
import { BookingBookingUnitItems } from "./booking-booking-unit-items.tsx";
import { octoMessages } from "./index.ts";

afterEach(cleanup);
stubDialogs();

const bookingUnitItem = {
  id: "c1",
  unitType: "Sample unitType",
  bookingId: "22222222-2222-4222-8222-222222222222",
  productUnitId: "11111111-1111-4111-8111-111111111111",
  version: "v1",
  createdAt: "2026-11-26T10:00:00Z",
  updatedAt: "2026-11-26T10:00:00Z",
};
const list = (items: readonly unknown[]) => () => ({ items, nextCursor: null });
const answers = {
  "GET /api/v1/bookingunititems": list([bookingUnitItem]),
  "GET /api/v1/productunits": list([{ id: "11111111-1111-4111-8111-111111111111", name: "Sample name" }]),
  "GET /api/v1/productunits/{productunitId}": () => ({ id: "11111111-1111-4111-8111-111111111111", name: "Sample name" }),
};

function section(client: ReturnType<typeof fakeClient>["client"], permissions: readonly string[]) {
  render(
    <Providers client={client} permissions={permissions} messages={octoMessages.en}>
      <BookingBookingUnitItems bookingId="22222222-2222-4222-8222-222222222222" />
    </Providers>,
  );
}

describe("the booking unit items of a booking", () => {
  it("lists the booking unit items whose booking id is the open one", async () => {
    const { client, calls } = fakeClient(answers);
    section(client, ["Octo.BookingUnitItems.Read"]);
    expect(await screen.findByText("Sample unitType")).toBeTruthy();
    const read = calls.find((c) => c.method === "GET" && c.path === "/api/v1/bookingunititems")?.options as { filter: Record<string, string> };
    expect(read.filter).toEqual({ bookingId: "22222222-2222-4222-8222-222222222222" });
  });

  it("shows nothing to a person who may not read them", () => {
    const { client, calls } = fakeClient(answers);
    section(client, []);
    expect(screen.queryByRole("region")).toBeNull();
    expect(calls).toHaveLength(0);
  });

  it("adds a booking unit item to the open booking", async () => {
    const { client, calls } = fakeClient({
      ...answers,
      "POST /api/v1/bookingunititems": () => bookingUnitItem,
    });
    section(client, ["Octo.BookingUnitItems.Read", "Octo.BookingUnitItems.Create", "Octo.ProductUnits.Read"]);
    await screen.findByText("Sample unitType");
    fireEvent.change(await screen.findByLabelText(/^Product\ unit$/), { target: { value: "Sample" } });
    fireEvent.click(await screen.findByRole("option", { name: "Sample name" }));
    fireEvent.click(screen.getByRole("button", { name: "New booking unit item" }));
    await waitFor(() => {
      expect(calls.filter((c) => c.method === "POST")).toHaveLength(1);
    });
    const post = calls.find((c) => c.method === "POST")?.options as { body: Record<string, unknown>; headers: Record<string, string> };
    expect(post.body.bookingId).toBe("22222222-2222-4222-8222-222222222222");
    expect(post.headers["Idempotency-Key"]).toBeTruthy();
  });
});
