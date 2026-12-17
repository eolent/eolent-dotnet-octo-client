// The frontend module of Octo: its routes, menu entries and "+ Create" entries, and its texts. `eolent entity add --ui` adds an entity at the marked lines; the rest is yours.
import type { ComponentType } from "react";
import type { ModuleRegistration } from "@eolent/core";
import { ProductPage } from "./product.tsx";
import { productMessages } from "./product.messages.ts";
import { ProductOptionPage } from "./product-option.tsx";
import { productOptionMessages } from "./product-option.messages.ts";
import { ProductUnitPage } from "./product-unit.tsx";
import { productUnitMessages } from "./product-unit.messages.ts";
import { AvailabilitySlotPage } from "./availability-slot.tsx";
import { availabilitySlotMessages } from "./availability-slot.messages.ts";
import { BookingPage } from "./booking.tsx";
import { bookingMessages } from "./booking.messages.ts";
import { BookingUnitItemPage } from "./booking-unit-item.tsx";
import { bookingUnitItemMessages } from "./booking-unit-item.messages.ts";
// eolent:imports

/** Register it with `registry.register(octoModule())` and `catalog.register("octo", octoMessages)` (src/modules/index.ts does). */
export function octoModule(): ModuleRegistration<ComponentType> {
  return {
    name: "Octo",
    routes: [
      { id: "octo.products", path: "/products", component: ProductPage, permission: "Octo.Products.Read" },
      { id: "octo.products.record", path: "/products/:id", component: ProductPage, permission: "Octo.Products.Read" },
      { id: "octo.product-options", path: "/product-options", component: ProductOptionPage, permission: "Octo.ProductOptions.Read" },
      { id: "octo.product-options.record", path: "/product-options/:id", component: ProductOptionPage, permission: "Octo.ProductOptions.Read" },
      { id: "octo.product-units", path: "/product-units", component: ProductUnitPage, permission: "Octo.ProductUnits.Read" },
      { id: "octo.product-units.record", path: "/product-units/:id", component: ProductUnitPage, permission: "Octo.ProductUnits.Read" },
      { id: "octo.availability-slots", path: "/availability-slots", component: AvailabilitySlotPage, permission: "Octo.AvailabilitySlots.Read" },
      { id: "octo.availability-slots.record", path: "/availability-slots/:id", component: AvailabilitySlotPage, permission: "Octo.AvailabilitySlots.Read" },
      { id: "octo.bookings", path: "/bookings", component: BookingPage, permission: "Octo.Bookings.Read" },
      { id: "octo.bookings.record", path: "/bookings/:id", component: BookingPage, permission: "Octo.Bookings.Read" },
      { id: "octo.booking-unit-items", path: "/booking-unit-items", component: BookingUnitItemPage, permission: "Octo.BookingUnitItems.Read" },
      { id: "octo.booking-unit-items.record", path: "/booking-unit-items/:id", component: BookingUnitItemPage, permission: "Octo.BookingUnitItems.Read" },
      // eolent:routes
    ],
    menu: [
      { id: "octo.menu.products", label: "octo.product.menu", route: "octo.products", permission: "Octo.Products.Read" },
      { id: "octo.menu.product-options", label: "octo.productOption.menu", route: "octo.product-options", permission: "Octo.ProductOptions.Read" },
      { id: "octo.menu.product-units", label: "octo.productUnit.menu", route: "octo.product-units", permission: "Octo.ProductUnits.Read" },
      { id: "octo.menu.availability-slots", label: "octo.availabilitySlot.menu", route: "octo.availability-slots", permission: "Octo.AvailabilitySlots.Read" },
      { id: "octo.menu.bookings", label: "octo.booking.menu", route: "octo.bookings", permission: "Octo.Bookings.Read" },
      { id: "octo.menu.booking-unit-items", label: "octo.bookingUnitItem.menu", route: "octo.booking-unit-items", permission: "Octo.BookingUnitItems.Read" },
      // eolent:menu
    ],
    create: [
      { id: "octo.create.bookings", label: "octo.booking.new", route: "octo.bookings", permission: "Octo.Bookings.Create" },
      { id: "octo.create.booking-unit-items", label: "octo.bookingUnitItem.new", route: "octo.booking-unit-items", permission: "Octo.BookingUnitItems.Create" },
      // eolent:create
    ],
  };
}

export const octoMessages = {
  en: {
    ...productMessages.en,
    ...productOptionMessages.en,
    ...productUnitMessages.en,
    ...availabilitySlotMessages.en,
    ...bookingMessages.en,
    ...bookingUnitItemMessages.en,
    // eolent:messages-en
  },
  cs: {
    ...productMessages.cs,
    ...productOptionMessages.cs,
    ...productUnitMessages.cs,
    ...availabilitySlotMessages.cs,
    ...bookingMessages.cs,
    ...bookingUnitItemMessages.cs,
    // eolent:messages-cs
  },
};
