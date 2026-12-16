// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { Providers, fakeClient as fakeClientOf, stubDialogs } from "../../test-support.tsx";
import { ProductOptionPage } from "./product-option.tsx";
import { octoMessages } from "./index.ts";

afterEach(cleanup);
stubDialogs();

const productOption = {
  id: "r1",
  name: "Sample name",
  supplierId: "Sample supplierId",
  productId: "11111111-1111-4111-8111-111111111111",
  internalName: "Sample internalName",
  isDefault: false,
  version: "v1",
  createdAt: "2026-11-26T10:00:00Z",
  updatedAt: "2026-11-26T10:00:00Z",
};
const readAndCreate = ["Octo.ProductOptions.Read", "Octo.Products.Read"];
const list = (items: readonly unknown[]) => () => ({ items, nextCursor: null });

/** The answers of the pickers of this page: what they search and read by id. */
const pickerAnswers = {
  "GET /api/v1/products": list([{ id: "11111111-1111-4111-8111-111111111111", name: "Sample name" }]),
  "GET /api/v1/products/{productId}": () => ({ id: "11111111-1111-4111-8111-111111111111", name: "Sample name" }),
};
const fakeClient = (answers: Parameters<typeof fakeClientOf>[0]) => fakeClientOf({ ...pickerAnswers, ...answers });

function page(client: ReturnType<typeof fakeClient>["client"], permissions: readonly string[]) {
  render(
    <Providers client={client} permissions={permissions} messages={octoMessages.en}>
      <ProductOptionPage />
    </Providers>,
  );
}

describe("the ProductOption screens", () => {
  it("lists the product options", async () => {
    const { client } = fakeClient({ "GET /api/v1/productoptions": list([productOption]) });
    page(client, readAndCreate);
    expect(await screen.findByRole("link", { name: "Sample supplierId" })).toBeTruthy();
  });
  it("shows the product of a row by its name, as a link to its page", async () => {
    const { client } = fakeClient({ "GET /api/v1/productoptions": list([productOption]) });
    page(client, readAndCreate);
    await waitFor(() => {
      const links = screen.getAllByRole("link").filter((l) => l.getAttribute("href") === "/products/11111111-1111-4111-8111-111111111111");
      expect(links.length).toBeGreaterThan(0);
      expect(links.every((l) => l.textContent === "Sample name")).toBe(true);
    });
  });

  it("shows the product of the open record by its name, as a link to its page", async () => {
    const { client } = fakeClient({
      "GET /api/v1/productoptions": list([productOption]),
      "GET /api/v1/productoptions/{productoptionId}": () => productOption,
    });
    page(client, readAndCreate);
    fireEvent.click(await screen.findByRole("link", { name: "Sample supplierId" }));
    // The option is named by its product and its own name.
    const record = await screen.findByRole("region", { name: "Sample name · Sample name" });
    const link = [...record.querySelectorAll("a")].find((a) => a.getAttribute("href") === "/products/11111111-1111-4111-8111-111111111111");
    expect(link?.textContent).toBe("Sample name");
  });

  it("reads no product for a person who may not read them, and shows the id", async () => {
    const { client, calls } = fakeClient({ "GET /api/v1/productoptions": list([productOption]) });
    page(client, readAndCreate.filter((p) => p !== "Octo.Products.Read"));
    expect((await screen.findAllByText("11111111-1111-4111-8111-111111111111")).length).toBeGreaterThan(0);
    expect(calls.filter((c) => c.path === "/api/v1/products/{productId}")).toHaveLength(0);
  });
});
