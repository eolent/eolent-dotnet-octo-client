// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { ApiError } from "@eolent/api-client";
import { Providers, fakeClient, stubDialogs } from "../../test-support.tsx";
import { ProductPage } from "./product.tsx";
import { octoMessages } from "./index.ts";

afterEach(cleanup);
stubDialogs();

const product = {
  id: "p1",
  name: "Sunset kayak tour",
  supplierId: "prod-kayak",
  internalName: "Sunset kayak tour",
  timeZone: "Europe/Prague",
  defaultCurrency: "EUR",
  availabilityType: "START_TIME",
  version: "v1",
  createdAt: "2026-11-26T10:00:00Z",
  updatedAt: "2026-11-26T10:00:00Z",
};
const option = { id: "o1", productId: "p1", supplierId: "DEFAULT", name: "Default", internalName: "Default", isDefault: true, version: "v1", createdAt: "2026-11-26T10:00:00Z", updatedAt: "2026-11-26T10:00:00Z" };
const units = [
  { id: "u1", productOptionId: "o1", supplierId: "adult", type: "ADULT", internalName: "Adult", reference: null, version: "v1", createdAt: "2026-11-26T10:00:00Z", updatedAt: "2026-11-26T10:00:00Z" },
  { id: "u2", productOptionId: "o1", supplierId: "child", type: "CHILD", internalName: "Child", reference: null, version: "v1", createdAt: "2026-11-26T10:00:00Z", updatedAt: "2026-11-26T10:00:00Z" },
];
const reader = ["Octo.Products.Read", "Octo.ProductOptions.Read", "Octo.ProductUnits.Read"];
const list = (items: readonly unknown[]) => () => ({ items, nextCursor: null });
const answers = {
  "GET /api/v1/products": list([product]),
  "GET /api/v1/products/{productId}": () => product,
  "GET /api/v1/productoptions": list([option]),
  "GET /api/v1/productunits": list(units),
};

function page(client: ReturnType<typeof fakeClient>["client"], permissions: readonly string[]) {
  render(
    <Providers client={client} permissions={permissions} messages={octoMessages.en}>
      <ProductPage />
    </Providers>,
  );
}

describe("the Products page", () => {
  it("lists the products with their supplier id, time zone and currency", async () => {
    const { client } = fakeClient(answers);
    page(client, reader);
    expect(await screen.findByRole("link", { name: "Sunset kayak tour" })).toBeTruthy();
    expect(screen.getByText("prod-kayak")).toBeTruthy();
    expect(screen.getByText("Europe/Prague")).toBeTruthy();
    expect(screen.getByText("EUR")).toBeTruthy();
  });

  it("is read-only: no create, no edit, and no sync without its permission", async () => {
    const { client } = fakeClient(answers);
    page(client, reader);
    fireEvent.click(await screen.findByRole("link", { name: "Sunset kayak tour" }));
    await screen.findByRole("table", { name: "Product options" });
    expect(screen.queryByRole("button", { name: /^New/ })).toBeNull();
    expect(screen.queryByRole("button", { name: "Edit" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Sync now" })).toBeNull();
  });

  it("shows a product's options and each option's units", async () => {
    const { client, calls } = fakeClient(answers);
    page(client, reader);
    fireEvent.click(await screen.findByRole("link", { name: "Sunset kayak tour" }));
    const options = await screen.findByRole("table", { name: "Product options" });
    expect(within(options).getByRole("link", { name: "DEFAULT" })).toBeTruthy();
    const unitList = await within(options).findByRole("list", { name: "Product units" });
    expect(within(unitList).getByRole("link", { name: "ADULT · Adult" })).toBeTruthy();
    expect(within(unitList).getByRole("link", { name: "CHILD · Child" })).toBeTruthy();
    const optionRead = calls.find((c) => c.path === "/api/v1/productoptions")?.options as { filter: Record<string, string> };
    expect(optionRead.filter).toEqual({ productId: "p1" });
    const unitRead = calls.find((c) => c.path === "/api/v1/productunits")?.options as { filter: Record<string, string> };
    expect(unitRead.filter).toEqual({ productOptionId: "o1" });
  });

  it("syncs now, shows the counts and reads the list again", async () => {
    const { client, calls } = fakeClient({ ...answers, "POST /api/v1/products/actions/sync": () => ({ added: 2, updated: 1, removed: 0 }) });
    page(client, [...reader, "Octo.Products.Sync"]);
    await screen.findByRole("link", { name: "Sunset kayak tour" });
    const listReads = () => calls.filter((c) => c.method === "GET" && c.path === "/api/v1/products").length;
    const before = listReads();
    fireEvent.click(screen.getByRole("button", { name: "Sync now" }));
    expect(await screen.findByText("Synced: 2 added, 1 updated, 0 removed.")).toBeTruthy();
    await waitFor(() => {
      expect(listReads()).toBeGreaterThan(before);
    });
  });

  it("shows the supplier's refusal of a sync", async () => {
    const refused = new ApiError({
      type: "urn:eolent:error:Octo.Supplier.Refused",
      title: "The supplier refused the call.",
      status: 409,
      code: "Octo.Supplier.Refused",
      detail: "FORBIDDEN/CONNECTION_NOT_FOUND: the key is not known",
      traceId: "t1",
    });
    const { client } = fakeClient({
      ...answers,
      "POST /api/v1/products/actions/sync": () => {
        throw refused;
      },
    });
    page(client, [...reader, "Octo.Products.Sync"]);
    await screen.findByRole("link", { name: "Sunset kayak tour" });
    fireEvent.click(screen.getByRole("button", { name: "Sync now" }));
    expect(await screen.findByText(/CONNECTION_NOT_FOUND/)).toBeTruthy();
  });
});
