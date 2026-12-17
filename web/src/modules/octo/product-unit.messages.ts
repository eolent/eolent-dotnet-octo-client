// The texts of the ProductUnit screens, by culture. Every key starts with the module's name (`octo.`). The backend's own localization resources are applied over these; add a culture by adding a block.
export const productUnitMessages = {
  en: {
    "octo.productUnit.title": "Product units",
    "octo.productUnit.menu": "Product units",
    "octo.productUnit.none": "There are no product units yet.",
    "octo.productUnit.field.name": "Name",
    "octo.productUnit.field.supplierId": "Supplier id",
    "octo.productUnit.field.productOptionId": "Product option",
    "octo.productUnit.field.type": "Type",
    "octo.productUnit.find.productOptionId": "Find a product option",
    "octo.productUnit.pickMore": "Only the first matches are shown: type more to narrow the list.",
    "octo.productUnit.cancel": "Cancel",
    "octo.productUnit.more": "Load more",
    "octo.productUnit.yes": "Yes",
    "octo.productUnit.no": "No",
  },
  cs: {
    // The names of this entity and its fields (the first 6 entries) are still the English words: translate them. The rest is Czech already.
    "octo.productUnit.title": "Product units",
    "octo.productUnit.menu": "Product units",
    "octo.productUnit.field.name": "Name",
    "octo.productUnit.field.supplierId": "Supplier id",
    "octo.productUnit.field.productOptionId": "Product option",
    "octo.productUnit.field.type": "Type",
    "octo.productUnit.none": "Zatím tu nic není.",
    "octo.productUnit.find.productOptionId": "Najít záznam",
    "octo.productUnit.pickMore": "Zobrazí se jen první shody: pište dál a seznam se zúží.",
    "octo.productUnit.cancel": "Zrušit",
    "octo.productUnit.more": "Načíst další",
    "octo.productUnit.yes": "Ano",
    "octo.productUnit.no": "Ne",
  },
} as const;
