// Which actions a booking offers in each state: the same table as the backend's BookingStateMachine.Allows (src/OctoClient.Octo/OctoClient.Octo.Domain/BookingStateMachine.cs). The backend is the authority (it answers
// 409 Octo.Booking.NotAllowed otherwise); this only keeps the buttons a state does not allow off the screen.

export type BookingStatus = "Draft" | "OnHold" | "Confirmed" | "Cancelled" | "Expired" | "Failed" | "Unknown";

export type BookingActionId = "reserve" | "confirm" | "extend" | "cancel" | "read-back" | "mark-failed";

/** The actions, in the order the page shows them. */
export const bookingActionIds: readonly BookingActionId[] = ["reserve", "confirm", "extend", "cancel", "read-back", "mark-failed"];

/** Whether a booking in `status` allows `action`. Read-back is allowed in every state: a GET changes nothing at the supplier. */
export function allows(status: string | null | undefined, action: BookingActionId): boolean {
  switch (action) {
    case "reserve":
      return status === "Draft";
    case "confirm":
    case "extend":
      return status === "OnHold";
    case "cancel":
      return status === "OnHold" || status === "Confirmed";
    case "read-back":
      return true;
    case "mark-failed":
      return status === "Unknown";
  }
}

/** The actions a booking in `status` offers. */
export function actionsOf(status: string | null | undefined): BookingActionId[] {
  return bookingActionIds.filter((action) => allows(status, action));
}

/** The permission of each action (module.json). */
export const actionPermissions: Readonly<Record<BookingActionId, string>> = {
  reserve: "Octo.Bookings.Reserve",
  confirm: "Octo.Bookings.Confirm",
  extend: "Octo.Bookings.Extend",
  cancel: "Octo.Bookings.Cancel",
  "read-back": "Octo.Bookings.ReadBack",
  "mark-failed": "Octo.Bookings.MarkFailed",
};
