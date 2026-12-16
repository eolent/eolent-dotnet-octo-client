// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { Providers, fakeClient as fakeClientOf, stubDialogs } from "../../test-support.tsx";
import { AvailabilitySlotPage } from "./availability-slot.tsx";
import { octoMessages } from "./index.ts";

afterEach(cleanup);
stubDialogs();

const availabilitySlot = {
  id: "r1",
  supplierId: "Sample supplierId",
  productOptionId: "11111111-1111-4111-8111-111111111111",
  localDate: "2026-01-31",
  localDateTimeStart: "Sample localDateTimeStart",
  localDateTimeEnd: "Sample localDateTimeEnd",
  allDay: false,
  available: false,
  status: "Sample status",
  vacancies: 3,
  capacity: 3,
  version: "v1",
  createdAt: "2026-11-26T10:00:00Z",
  updatedAt: "2026-11-26T10:00:00Z",
};
const readAndCreate = ["Octo.AvailabilitySlots.Read", "Octo.ProductOptions.Read"];
const list = (items: readonly unknown[]) => () => ({ items, nextCursor: null });

/** The answers of the pickers of this page: what they search and read by id. */
const pickerAnswers = {
  "GET /api/v1/productoptions": list([{ id: "11111111-1111-4111-8111-111111111111", supplierId: "Sample supplierId" }]),
  "GET /api/v1/productoptions/{productoptionId}": () => ({ id: "11111111-1111-4111-8111-111111111111", supplierId: "Sample supplierId" }),
};
const fakeClient = (answers: Parameters<typeof fakeClientOf>[0]) => fakeClientOf({ ...pickerAnswers, ...answers });

function page(client: ReturnType<typeof fakeClient>["client"], permissions: readonly string[]) {
  render(
    <Providers client={client} permissions={permissions} messages={octoMessages.en}>
      <AvailabilitySlotPage />
    </Providers>,
  );
}

describe("the AvailabilitySlot screens", () => {
  it("lists the availability slots", async () => {
    const { client } = fakeClient({ "GET /api/v1/availabilityslots": list([availabilitySlot]) });
    page(client, readAndCreate);
    expect(await screen.findByRole("link", { name: "Sample supplierId" })).toBeTruthy();
  });
  it("shows the product option of a row by its name, as a link to its page", async () => {
    const { client } = fakeClient({ "GET /api/v1/availabilityslots": list([availabilitySlot]) });
    page(client, readAndCreate);
    await waitFor(() => {
      const links = screen.getAllByRole("link").filter((l) => l.getAttribute("href") === "/product-options/11111111-1111-4111-8111-111111111111");
      expect(links.length).toBeGreaterThan(0);
      expect(links.every((l) => l.textContent === "Sample supplierId")).toBe(true);
    });
  });

  it("shows the product option of the open record by its name, as a link to its page", async () => {
    const { client } = fakeClient({
      "GET /api/v1/availabilityslots": list([availabilitySlot]),
      "GET /api/v1/availabilityslots/{availabilityslotId}": () => availabilitySlot,
    });
    page(client, readAndCreate);
    fireEvent.click(await screen.findByRole("link", { name: "Sample supplierId" }));
    const record = await screen.findByRole("region", { name: "Sample supplierId" });
    const link = [...record.querySelectorAll("a")].find((a) => a.getAttribute("href") === "/product-options/11111111-1111-4111-8111-111111111111");
    expect(link?.textContent).toBe("Sample supplierId");
  });

  it("reads no product option for a person who may not read them, and shows the id", async () => {
    const { client, calls } = fakeClient({ "GET /api/v1/availabilityslots": list([availabilitySlot]) });
    page(client, readAndCreate.filter((p) => p !== "Octo.ProductOptions.Read"));
    expect((await screen.findAllByText("11111111-1111-4111-8111-111111111111")).length).toBeGreaterThan(0);
    expect(calls.filter((c) => c.path === "/api/v1/productoptions/{productoptionId}")).toHaveLength(0);
  });
});
