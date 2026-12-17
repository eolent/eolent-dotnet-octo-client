// The confirmation of a booking on hold: the contact's name and e-mail, then POST /api/v1/bookings/{id}/actions/confirm. A refusal of the supplier (409) is shown here, with its code.
import { useState } from "react";
import type { ReactNode } from "react";
import { ProblemAlert, useT } from "@eolent/shell";
import { Fields, FormActions, useValidation } from "@eolent/shell/forms";
import type { FieldSpec, Values } from "@eolent/shell/forms";
import { useChange } from "@eolent/shell/data";
import { Button, Section, Stack } from "@eolent/ui";
import { useAppClient } from "../../client-context.tsx";

export function BookingConfirm(props: { readonly bookingId: string; readonly onConfirmed: () => void }): ReactNode {
  const t = useT();
  const client = useAppClient();
  const change = useChange();
  const specs: readonly FieldSpec[] = [
    { name: "fullName", label: t("octo.booking.field.contactFullName"), required: true, maxLength: 200 },
    { name: "emailAddress", label: t("octo.booking.field.contactEmailAddress"), required: true, maxLength: 200, type: "email" },
  ];
  const validation = useValidation(specs);
  const [values, setValues] = useState<Values>({});
  return (
    <Section title={t("octo.booking.confirm.title")} level={3}>
      <form
        noValidate
        onSubmit={(event) => {
          event.preventDefault();
          if (!validation.check(values)) {
            return;
          }
          void change
            .run(
              () =>
                client.post("/api/v1/bookings/{bookingId}/actions/confirm", {
                  path: { bookingId: props.bookingId },
                  body: { fullName: (values.fullName ?? "").trim(), emailAddress: (values.emailAddress ?? "").trim() },
                }),
              { success: t("octo.booking.done.confirm"), failure: "inline" },
            )
            .then((booking) => {
              if (booking !== undefined) {
                props.onConfirmed();
              }
            });
        }}
      >
        <Stack>
          <Fields
            prefix="confirm-booking"
            specs={specs}
            values={values}
            errors={{ ...validation.errors, ...change.fields }}
            disabled={change.pending}
            onChange={(name, value) => {
              setValues((previous) => ({ ...previous, [name]: value }));
              validation.edit(name, { ...values, [name]: value });
            }}
          />
          {change.problem === undefined ? null : <ProblemAlert problem={change.problem} />}
          <FormActions>
            <Button type="submit" disabled={change.pending}>
              {t("octo.booking.action.confirm")}
            </Button>
          </FormActions>
        </Stack>
      </form>
    </Section>
  );
}
