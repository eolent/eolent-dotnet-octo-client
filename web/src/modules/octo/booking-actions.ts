// Which actions a booking in each state offers: the same table as the backend's BookingStateMachine (src/OctoClient.Octo/OctoClient.Octo.Application/BookingStateMachine.cs). The backend has the last word
// (an action its state does not allow answers 409); this table only decides which buttons the booking page shows.
export type BookingStatus = "Draft" | "OnHold" | "Confirmed" | "Cancelled" | "Expired" | "Failed" | "Unknown";

export type BookingActionName = "reserve" | "confirm" | "cancel" | "extend" | "read-back" | "mark-failed";

export const bookingActionsByStatus: Readonly<Record<BookingStatus, readonly BookingActionName[]>> = {
  Draft: ["reserve"],
  OnHold: ["confirm", "cancel", "extend", "read-back"],
  Confirmed: ["cancel", "read-back"],
  Cancelled: ["read-back"],
  Expired: ["read-back"],
  Failed: [],
  // A booking in Unknown never sends POST /bookings again: only a read-back or mark-failed.
  Unknown: ["read-back", "mark-failed"],
};

/** The actions a booking in `status` offers; none for a state this table does not know. */
export function bookingActionsOf(status: string | null | undefined): readonly BookingActionName[] {
  return status !== null && status !== undefined && Object.hasOwn(bookingActionsByStatus, status) ? bookingActionsByStatus[status as BookingStatus] : [];
}

/** The permission of each action (module.json). */
export const bookingActionPermissions: Readonly<Record<BookingActionName, string>> = {
  reserve: "Octo.Bookings.Reserve",
  confirm: "Octo.Bookings.Confirm",
  cancel: "Octo.Bookings.Cancel",
  extend: "Octo.Bookings.Extend",
  "read-back": "Octo.Bookings.ReadBack",
  "mark-failed": "Octo.Bookings.MarkFailed",
};

/** The badge tone of each state. */
export const bookingStatusTones = {
  Draft: "secondary",
  OnHold: "outline",
  Confirmed: "success",
  Cancelled: "secondary",
  Expired: "secondary",
  Failed: "destructive",
  Unknown: "destructive",
} as const;
