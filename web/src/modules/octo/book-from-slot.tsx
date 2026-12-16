// A booking made from a slot: how many of each unit of the slot's option and a reseller reference; it creates the draft (POST /api/v1/bookings) and its unit items, then links to the booking,
// where it is reserved and confirmed.
import { useState } from "react";
import type { ReactNode } from "react";
import { ProblemAlert, RecordLink, useT } from "@eolent/shell";
import { Fields, FormActions } from "@eolent/shell/forms";
import type { FieldSpec, Values } from "@eolent/shell/forms";
import { useChange, useList } from "@eolent/shell/data";
import { Button, Spinner, Stack } from "@eolent/ui";
import { useAppClient } from "../../client-context.tsx";
import { textOf } from "../fields.ts";

export interface SlotToBook {
  readonly id: string;
  readonly productOptionId: string;
  readonly start: string;
}

/** The unit items of the quantities: one item per person, in the order of the units. */
export function unitItemsOf(units: readonly { readonly id: string }[], values: Values): readonly string[] {
  return units.flatMap((unit) => {
    const count = Number.parseInt(values[`unit-${unit.id}`] ?? "", 10);
    return Number.isFinite(count) && count > 0 ? Array.from({ length: Math.min(count, 50) }, () => unit.id) : [];
  });
}

export function BookFromSlot(props: { readonly slot: SlotToBook; readonly onCancel: () => void }): ReactNode {
  const t = useT();
  const client = useAppClient();
  const change = useChange();
  const [values, setValues] = useState<Values>({});
  const [created, setCreated] = useState<string | undefined>(undefined);
  const [empty, setEmpty] = useState(false);
  const units = useList(
    (cursor, signal) =>
      client.get("/api/v1/productunits", {
        query: { limit: 100, ...(cursor === undefined ? {} : { cursor }) },
        filter: { productOptionId: props.slot.productOptionId },
        signal,
      }),
    [client, props.slot.productOptionId],
  );
  if (created !== undefined) {
    return (
      <Stack>
        <p>{t("octo.booking.fromSlot.created")}</p>
        <RecordLink base="/bookings" id={created}>
          {t("octo.booking.fromSlot.open")}
        </RecordLink>
      </Stack>
    );
  }
  const specs: readonly FieldSpec[] = [
    ...units.items.map((unit): FieldSpec => ({ name: `unit-${unit.id}`, label: t("octo.booking.fromSlot.quantity", { unit: textOf(unit.name) }), type: "integer" })),
    { name: "resellerReference", label: t("octo.booking.field.resellerReference"), maxLength: 100 },
  ];
  return (
    <form
      noValidate
      onSubmit={(event) => {
        event.preventDefault();
        const items = unitItemsOf(units.items, values);
        setEmpty(items.length === 0);
        if (items.length === 0) {
          return;
        }
        const reference = (values.resellerReference ?? "").trim();
        void change
          .run(
            async (key) => {
              const booking = await client.post("/api/v1/bookings", {
                body: { availabilitySlotId: props.slot.id, resellerReference: reference === "" ? null : reference },
                headers: { "Idempotency-Key": key },
              });
              for (const [index, productUnitId] of items.entries()) {
                await client.post("/api/v1/bookingunititems", {
                  body: { bookingId: booking.id, productUnitId, unitType: null },
                  headers: { "Idempotency-Key": `${key}-${String(index)}` },
                });
              }
              return booking;
            },
            { create: true },
          )
          .then((booking) => {
            if (booking !== undefined) {
              setCreated(booking.id);
            }
          });
      }}
    >
      <Stack>
        {units.loading && units.items.length === 0 ? <Spinner label={t("shell.loading")} /> : null}
        {units.problem === undefined ? null : <ProblemAlert problem={units.problem} onRetry={units.reload} />}
        <Fields
          prefix="book-from-slot"
          specs={specs}
          values={values}
          errors={change.fields}
          disabled={change.pending}
          onChange={(name, value) => {
            setValues((previous) => ({ ...previous, [name]: value }));
          }}
        />
        {empty ? <p role="alert">{t("octo.booking.fromSlot.none")}</p> : null}
        {change.problem === undefined ? null : <ProblemAlert problem={change.problem} />}
        <FormActions>
          <Button variant="outline" onClick={props.onCancel}>
            {t("octo.booking.cancel")}
          </Button>
          <Button type="submit" disabled={change.pending}>
            {t("octo.booking.create")}
          </Button>
        </FormActions>
      </Stack>
    </form>
  );
}
