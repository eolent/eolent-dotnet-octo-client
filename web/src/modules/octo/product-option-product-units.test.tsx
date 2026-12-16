// @vitest-environment jsdom
import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { Providers, fakeClient, stubDialogs } from "../../test-support.tsx";
import { ProductOptionProductUnits } from "./product-option-product-units.tsx";
import { octoMessages } from "./index.ts";

afterEach(cleanup);
stubDialogs();

const productUnit = {
  id: "c1",
  internalName: "Sample internalName",
  supplierId: "Sample supplierId",
  productOptionId: "22222222-2222-4222-8222-222222222222",
  type: "Sample type",
  reference: "Sample reference",
  version: "v1",
  createdAt: "2026-11-26T10:00:00Z",
  updatedAt: "2026-11-26T10:00:00Z",
};
const list = (items: readonly unknown[]) => () => ({ items, nextCursor: null });
const answers = {
  "GET /api/v1/productunits": list([productUnit]),
};

function section(client: ReturnType<typeof fakeClient>["client"], permissions: readonly string[]) {
  render(
    <Providers client={client} permissions={permissions} messages={octoMessages.en}>
      <ProductOptionProductUnits productOptionId="22222222-2222-4222-8222-222222222222" />
    </Providers>,
  );
}

describe("the product units of a product option", () => {
  it("lists the product units whose product option id is the open one", async () => {
    const { client, calls } = fakeClient(answers);
    section(client, ["Octo.ProductUnits.Read"]);
    expect(await screen.findByText("Sample supplierId")).toBeTruthy();
    const read = calls.find((c) => c.method === "GET" && c.path === "/api/v1/productunits")?.options as { filter: Record<string, string> };
    expect(read.filter).toEqual({ productOptionId: "22222222-2222-4222-8222-222222222222" });
  });

  it("shows nothing to a person who may not read them", () => {
    const { client, calls } = fakeClient(answers);
    section(client, []);
    expect(screen.queryByRole("region")).toBeNull();
    expect(calls).toHaveLength(0);
  });
});
