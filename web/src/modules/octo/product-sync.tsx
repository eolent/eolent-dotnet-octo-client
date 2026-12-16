// The product sync run now (POST /api/v1/products/actions/sync), in the header of the products list: the counts in a toast, a refusal of the supplier (409) as the shell's problem toast.
import type { ReactNode } from "react";
import { Allowed } from "@eolent/core/react";
import { useT, useToast } from "@eolent/shell";
import { useChange } from "@eolent/shell/data";
import { Button } from "@eolent/ui";
import { useAppClient } from "../../client-context.tsx";

export function ProductSyncButton(props: { readonly onSynced: () => void }): ReactNode {
  return (
    <Allowed permission="Octo.Products.Sync">
      <ProductSync onSynced={props.onSynced} />
    </Allowed>
  );
}

function ProductSync(props: { readonly onSynced: () => void }): ReactNode {
  const t = useT();
  const client = useAppClient();
  const change = useChange();
  const toast = useToast();
  return (
    <Button
      disabled={change.pending}
      onClick={() => {
        void change.run(() => client.post("/api/v1/products/actions/sync", {}), { success: null, failure: "toast" }).then((result) => {
          if (result !== undefined) {
            toast.notify(t("octo.product.synced", { added: result.added, updated: result.updated, removed: result.removed }), "success");
            props.onSynced();
          }
        });
      }}
    >
      {t("octo.product.sync")}
    </Button>
  );
}
