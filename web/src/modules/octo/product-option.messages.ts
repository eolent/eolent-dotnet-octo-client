// The texts of the ProductOption screens, by culture. Every key starts with the module's name (`octo.`). The backend's own localization resources are applied over these; add a culture by adding a block.
export const productOptionMessages = {
  en: {
    "octo.productOption.title": "Product options",
    "octo.productOption.menu": "Product options",
    "octo.productOption.none": "There are no product options yet.",
    "octo.productOption.field.name": "Name",
    "octo.productOption.field.supplierId": "Supplier id",
    "octo.productOption.field.productId": "Product",
    "octo.productOption.field.isDefault": "Is default",
    "octo.productOption.find.productId": "Find a product",
    "octo.productOption.pickMore": "Only the first matches are shown: type more to narrow the list.",
    "octo.productOption.cancel": "Cancel",
    "octo.productOption.more": "Load more",
    "octo.productOption.yes": "Yes",
    "octo.productOption.no": "No",
  },
  cs: {
    // The names of this entity and its fields (the first 6 entries) are still the English words: translate them. The rest is Czech already.
    "octo.productOption.title": "Product options",
    "octo.productOption.menu": "Product options",
    "octo.productOption.field.name": "Name",
    "octo.productOption.field.supplierId": "Supplier id",
    "octo.productOption.field.productId": "Product",
    "octo.productOption.field.isDefault": "Is default",
    "octo.productOption.none": "Zatím tu nic není.",
    "octo.productOption.find.productId": "Najít záznam",
    "octo.productOption.pickMore": "Zobrazí se jen první shody: pište dál a seznam se zúží.",
    "octo.productOption.cancel": "Zrušit",
    "octo.productOption.more": "Načíst další",
    "octo.productOption.yes": "Ano",
    "octo.productOption.no": "Ne",
  },
} as const;
