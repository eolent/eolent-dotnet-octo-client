// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { Providers, fakeClient, stubDialogs } from "../../test-support.tsx";
import { AvailabilitySlotBookings } from "./availability-slot-bookings.tsx";
import { octoMessages } from "./index.ts";

afterEach(cleanup);
stubDialogs();

const booking = {
  id: "c1",
  resellerReference: "Sample resellerReference",
  uuid: "11111111-1111-4111-8111-111111111111",
  status: "Draft",
  supplierStatus: "Sample supplierStatus",
  supplierReference: "Sample supplierReference",
  availabilitySlotId: "22222222-2222-4222-8222-222222222222",
  availabilityId: "Sample availabilityId",
  supplierProductId: "Sample supplierProductId",
  supplierOptionId: "Sample supplierOptionId",
  utcExpiresAt: "2026-01-31T12:00:00Z",
  fullName: "Sample fullName",
  emailAddress: "Sample emailAddress",
  lastError: "Sample lastError",
  readBackAttempts: 3,
  nextReadBackAt: "2026-01-31T12:00:00Z",
  version: "v1",
  createdAt: "2026-11-26T10:00:00Z",
  updatedAt: "2026-11-26T10:00:00Z",
};
const list = (items: readonly unknown[]) => () => ({ items, nextCursor: null });
const answers = {
  "GET /api/v1/bookings": list([booking]),
};

function section(client: ReturnType<typeof fakeClient>["client"], permissions: readonly string[]) {
  render(
    <Providers client={client} permissions={permissions} messages={octoMessages.en}>
      <AvailabilitySlotBookings availabilitySlotId="22222222-2222-4222-8222-222222222222" />
    </Providers>,
  );
}

describe("the bookings of an availability slot", () => {
  it("lists the bookings whose availability slot id is the open one", async () => {
    const { client, calls } = fakeClient(answers);
    section(client, ["Octo.Bookings.Read"]);
    expect(await screen.findByText("Sample resellerReference")).toBeTruthy();
    const read = calls.find((c) => c.method === "GET" && c.path === "/api/v1/bookings")?.options as { filter: Record<string, string> };
    expect(read.filter).toEqual({ availabilitySlotId: "22222222-2222-4222-8222-222222222222" });
  });

  it("shows nothing to a person who may not read them", () => {
    const { client, calls } = fakeClient(answers);
    section(client, []);
    expect(screen.queryByRole("region")).toBeNull();
    expect(calls).toHaveLength(0);
  });

  it("adds a booking to the open availability slot", async () => {
    const { client, calls } = fakeClient({
      ...answers,
      "POST /api/v1/bookings": () => booking,
    });
    section(client, ["Octo.Bookings.Read", "Octo.Bookings.Create"]);
    await screen.findByText("Sample resellerReference");

    fireEvent.click(screen.getByRole("button", { name: "New booking" }));
    await waitFor(() => {
      expect(calls.filter((c) => c.method === "POST")).toHaveLength(1);
    });
    const post = calls.find((c) => c.method === "POST")?.options as { body: Record<string, unknown>; headers: Record<string, string> };
    expect(post.body.availabilitySlotId).toBe("22222222-2222-4222-8222-222222222222");
    expect(post.headers["Idempotency-Key"]).toBeTruthy();
  });
});
