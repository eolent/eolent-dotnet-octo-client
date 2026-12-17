// The availability of a product option, under its detail on the ProductOption page: the option's slots in the window (oldest first), the refresh action and, for each slot that can be booked,
// a booking made from it with its unit items. Started by `eolent entity add --ui`; edited by hand.
import { useState } from "react";
import type { ReactNode } from "react";
import { Allowed } from "@eolent/core/react";
import { ProblemAlert, RecordLink, useT } from "@eolent/shell";
import { useChange, useList } from "@eolent/shell/data";
import {
  Button,
  Dialog,
  EmptyState,
  LoadMore,
  Section,
  Spinner,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@eolent/ui";
import { useAppClient } from "../../client-context.tsx";
import { textOf } from "../fields.ts";
import { BookFromSlot } from "./book-from-slot.tsx";
import type { SlotToBook } from "./book-from-slot.tsx";

/** The availability of the product option `productOptionId`, for a person who may read it (nothing is read for anyone else). */
export function ProductOptionAvailabilitySlots(props: { readonly productOptionId: string }): ReactNode {
  return (
    <Allowed permission="Octo.AvailabilitySlots.Read">
      <ProductOptionAvailabilitySlotsList productOptionId={props.productOptionId} />
    </Allowed>
  );
}

function ProductOptionAvailabilitySlotsList(props: { readonly productOptionId: string }): ReactNode {
  const t = useT();
  const client = useAppClient();
  const refresh = useChange();
  const [booking, setBooking] = useState<SlotToBook | undefined>(undefined);
  const list = useList(
    (cursor, signal) =>
      client.get("/api/v1/availabilityslots", {
        query: { limit: 100, ...(cursor === undefined ? {} : { cursor }) },
        filter: { productOptionId: props.productOptionId },
        signal,
      }),
    [client, props.productOptionId],
  );
  // The list is newest first; a slot's start as the supplier sent it sorts as written within one place.
  const slots = [...list.items].sort((a, b) => textOf(a.localDateTimeStart).localeCompare(textOf(b.localDateTimeStart)));
  return (
    <Section title={t("octo.availabilitySlot.title")} level={3}>
      <Stack>
        <Allowed permission="Octo.ProductOptions.RefreshAvailability">
          <div>
            <Button
              disabled={refresh.pending}
              onClick={() => {
                void refresh
                  .run(
                    () =>
                      client.post("/api/v1/productoptions/{productoptionId}/actions/refresh-availability", {
                        path: { productoptionId: props.productOptionId },
                        body: { days: null },
                      }),
                    { success: null, failure: "inline" },
                  )
                  .then((result) => {
                    if (result !== undefined) {
                      list.reload();
                    }
                  });
              }}
            >
              {t("octo.availabilitySlot.refresh")}
            </Button>
          </div>
        </Allowed>
        {refresh.problem === undefined ? null : <ProblemAlert problem={refresh.problem} />}
        {list.problem === undefined ? null : <ProblemAlert problem={list.problem} onRetry={list.reload} />}
        {slots.length === 0 ? null : (
          <Table aria-label={t("octo.availabilitySlot.title")}>
            <TableHeader>
              <TableRow>
                <TableHead>{t("octo.availabilitySlot.field.localDateTimeStart")}</TableHead>
                <TableHead>{t("octo.availabilitySlot.field.status")}</TableHead>
                <TableHead>{t("octo.availabilitySlot.field.vacancies")}</TableHead>
                <TableHead>{t("octo.availabilitySlot.field.capacity")}</TableHead>
                <TableHead>{t("octo.availabilitySlot.field.book")}</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {slots.map((slot) => (
                <TableRow key={slot.id}>
                  <TableCell>
                    <RecordLink base="/availability-slots" id={slot.id} variant="ghost" size="sm">
                      {textOf(slot.localDateTimeStart)}
                    </RecordLink>
                  </TableCell>
                  <TableCell>{textOf(slot.status)}</TableCell>
                  <TableCell>{textOf(slot.vacancies)}</TableCell>
                  <TableCell>{textOf(slot.capacity)}</TableCell>
                  <TableCell actions>
                    {slot.available === false ? null : (
                      <Allowed permission="Octo.Bookings.Create">
                        <Button
                          size="sm"
                          variant="outline"
                          onClick={() => {
                            setBooking({ id: slot.id, productOptionId: props.productOptionId, start: textOf(slot.localDateTimeStart) });
                          }}
                        >
                          {t("octo.booking.fromSlot")}
                        </Button>
                      </Allowed>
                    )}
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        )}
        {list.loading && list.items.length === 0 ? <Spinner label={t("shell.loading")} /> : null}
        {!list.loading && list.items.length === 0 && list.problem === undefined ? (
          <EmptyState>{t("octo.availabilitySlot.none")}</EmptyState>
        ) : null}
        <LoadMore
          hasMore={list.hasMore}
          loading={list.loading}
          onMore={list.more}
          label={t("octo.availabilitySlot.more")}
          loadingLabel={t("shell.loading")}
        />
      </Stack>
      <Dialog
        open={booking !== undefined}
        title={booking === undefined ? "" : t("octo.booking.fromSlot.title", { start: booking.start })}
        onClose={() => {
          setBooking(undefined);
        }}
      >
        {booking === undefined ? null : (
          <BookFromSlot
            slot={booking}
            onCancel={() => {
              setBooking(undefined);
            }}
          />
        )}
      </Dialog>
    </Section>
  );
}
