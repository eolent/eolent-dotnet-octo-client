// The units of one option, as a short list in the options table of a product's page (read only).
import type { ReactNode } from "react";
import { ProblemAlert, useT } from "@eolent/shell";
import { useList } from "@eolent/shell/data";
import { Spinner } from "@eolent/ui";
import { useAppClient } from "../../client-context.tsx";
import { textOf } from "../fields.ts";

export function ProductOptionUnitsInline(props: { readonly productOptionId: string }): ReactNode {
  const t = useT();
  const client = useAppClient();
  const list = useList(
    (cursor, signal) =>
      client.get("/api/v1/productunits", {
        query: { limit: 100, ...(cursor === undefined ? {} : { cursor }) },
        filter: { productOptionId: props.productOptionId },
        signal,
      }),
    [client, props.productOptionId],
  );
  if (list.problem !== undefined) {
    return <ProblemAlert problem={list.problem} onRetry={list.reload} />;
  }
  if (list.loading && list.items.length === 0) {
    return <Spinner label={t("shell.loading")} />;
  }
  if (list.items.length === 0) {
    return t("octo.productUnit.none");
  }
  return (
    <ul aria-label={t("octo.productUnit.title")}>
      {list.items.map((unit) => (
        <li key={unit.id}>
          {textOf(unit.name)}
          {textOf(unit.type) === "" ? null : ` (${textOf(unit.type)})`}
        </li>
      ))}
    </ul>
  );
}
