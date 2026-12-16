// @vitest-environment jsdom
import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { Providers, fakeClient, stubDialogs } from "../../test-support.tsx";
import { ProductProductOptions } from "./product-product-options.tsx";
import { octoMessages } from "./index.ts";

afterEach(cleanup);
stubDialogs();

const productOption = {
  id: "c1",
  name: "Sample name",
  supplierId: "Sample supplierId",
  productId: "22222222-2222-4222-8222-222222222222",
  internalName: "Sample internalName",
  isDefault: false,
  version: "v1",
  createdAt: "2026-11-26T10:00:00Z",
  updatedAt: "2026-11-26T10:00:00Z",
};
const list = (items: readonly unknown[]) => () => ({ items, nextCursor: null });
const answers = {
  "GET /api/v1/productoptions": list([productOption]),
};

function section(client: ReturnType<typeof fakeClient>["client"], permissions: readonly string[]) {
  render(
    <Providers client={client} permissions={permissions} messages={octoMessages.en}>
      <ProductProductOptions productId="22222222-2222-4222-8222-222222222222" />
    </Providers>,
  );
}

describe("the product options of a product", () => {
  it("lists the product options whose product id is the open one", async () => {
    const { client, calls } = fakeClient(answers);
    section(client, ["Octo.ProductOptions.Read"]);
    expect(await screen.findByText("Sample supplierId")).toBeTruthy();
    const read = calls.find((c) => c.method === "GET" && c.path === "/api/v1/productoptions")?.options as { filter: Record<string, string> };
    expect(read.filter).toEqual({ productId: "22222222-2222-4222-8222-222222222222" });
  });

  it("shows nothing to a person who may not read them", () => {
    const { client, calls } = fakeClient(answers);
    section(client, []);
    expect(screen.queryByRole("region")).toBeNull();
    expect(calls).toHaveLength(0);
  });
});
