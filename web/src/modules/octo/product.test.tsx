// @vitest-environment jsdom
import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { Providers, fakeClient, stubDialogs } from "../../test-support.tsx";
import { ProductPage } from "./product.tsx";
import { octoMessages } from "./index.ts";

afterEach(cleanup);
stubDialogs();

const product = {
  id: "r1",
  name: "Sample name",
  supplierId: "Sample supplierId",
  timeZone: "Sample timeZone",
  defaultCurrency: "Sample defaultCurrency",
  version: "v1",
  createdAt: "2026-11-26T10:00:00Z",
  updatedAt: "2026-11-26T10:00:00Z",
};
const readAndCreate = ["Octo.Products.Read"];
const list = (items: readonly unknown[]) => () => ({ items, nextCursor: null });

function page(client: ReturnType<typeof fakeClient>["client"], permissions: readonly string[]) {
  render(
    <Providers client={client} permissions={permissions} messages={octoMessages.en}>
      <ProductPage />
    </Providers>,
  );
}

describe("the Product screens", () => {
  it("lists the products", async () => {
    const { client } = fakeClient({ "GET /api/v1/products": list([product]) });
    page(client, readAndCreate);
    expect(await screen.findByRole("link", { name: "Sample name" })).toBeTruthy();
  });
});
