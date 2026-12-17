// The texts of the Product screens, by culture. Every key starts with the module's name (`octo.`). The backend's own localization resources are applied over these; add a culture by adding a block.
export const productMessages = {
  en: {
    "octo.product.sync": "Sync from the supplier",
    "octo.product.synced": "Synced: {added} added, {updated} updated, {removed} removed.",
    "octo.product.title": "Products",
    "octo.product.menu": "Products",
    "octo.product.none": "There are no products yet.",
    "octo.product.field.name": "Name",
    "octo.product.field.supplierId": "Supplier id",
    "octo.product.field.timeZone": "Time zone",
    "octo.product.field.defaultCurrency": "Default currency",
    "octo.product.cancel": "Cancel",
    "octo.product.more": "Load more",
    "octo.product.yes": "Yes",
    "octo.product.no": "No",
  },
  cs: {
    // The names of this entity and its fields (the first 6 entries) are still the English words: translate them. The rest is Czech already.
    "octo.product.title": "Products",
    "octo.product.menu": "Products",
    "octo.product.field.name": "Name",
    "octo.product.field.supplierId": "Supplier id",
    "octo.product.field.timeZone": "Time zone",
    "octo.product.field.defaultCurrency": "Default currency",
    "octo.product.none": "Zatím tu nic není.",
    "octo.product.cancel": "Zrušit",
    "octo.product.more": "Načíst další",
    "octo.product.yes": "Ano",
    "octo.product.no": "Ne",
  },
} as const;
