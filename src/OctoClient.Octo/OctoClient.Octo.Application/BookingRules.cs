using System;
using System.Collections.Generic;
using FluentValidation;

namespace OctoClient.Octo.Application;

/// <summary>
/// What a client sends to create a booking: a draft for one slot. Everything else of the booking (its uuid, its state, the supplier's ids and references) is the module's: the uuid is made here and the
/// supplier's product, option and availability ids are copied from the slot, so the draft can still be reserved after a refresh of the availability removed the slot.
/// </summary>
/// <param name="AvailabilitySlotId">The slot to book (required).</param>
/// <param name="ResellerReference">Our reference, sent to the supplier (optional).</param>
public sealed record CreateBooking(Guid? AvailabilitySlotId, string? ResellerReference);

/// <summary>The body of <c>confirm</c>: the lead traveller, sent to the supplier as the booking's contact.</summary>
/// <param name="FullName">The full name (required).</param>
/// <param name="EmailAddress">The e-mail address (required).</param>
public sealed record ConfirmBooking(string? FullName, string? EmailAddress);

/// <summary>The body of <c>cancel</c>.</summary>
/// <param name="Reason">Why, sent to the supplier (optional).</param>
public sealed record CancelBooking(string? Reason);

/// <summary>The rules of a new draft, and the lengths of the booking's columns.</summary>
public sealed class CreateBookingValidator : AbstractValidator<CreateBooking>
{
    /// <summary>The longest resellerReference.</summary>
    public const int ResellerReferenceLength = 100;

    /// <summary>The longest status.</summary>
    public const int StatusLength = 20;

    /// <summary>The codes a status takes (<c>BookingStatus</c>): a fixed list the code relies on. Renaming or removing one is a change of the code and of the rows (a migration that updates them).</summary>
    public static readonly IReadOnlyList<string> StatusValues = ["Draft", "OnHold", "Confirmed", "Cancelled", "Expired", "Failed", "Unknown"];

    /// <summary>The status of a new booking.</summary>
    public const string StatusDefault = "Draft";

    /// <summary>The longest supplierStatus.</summary>
    public const int SupplierStatusLength = 30;

    /// <summary>The longest supplierReference.</summary>
    public const int SupplierReferenceLength = 100;

    /// <summary>The longest availabilityId.</summary>
    public const int AvailabilityIdLength = 200;

    /// <summary>The longest supplierProductId.</summary>
    public const int SupplierProductIdLength = 200;

    /// <summary>The longest supplierOptionId.</summary>
    public const int SupplierOptionIdLength = 200;

    /// <summary>The longest fullName.</summary>
    public const int FullNameLength = 200;

    /// <summary>The longest emailAddress.</summary>
    public const int EmailAddressLength = 200;

    /// <summary>The longest lastError.</summary>
    public const int LastErrorLength = 500;

    /// <summary>Creates the validator.</summary>
    public CreateBookingValidator()
    {
        RuleFor(static e => e.AvailabilitySlotId).NotNull().NotEqual(Guid.Empty);
        RuleFor(static e => e.ResellerReference).MaximumLength(ResellerReferenceLength);
    }
}

/// <summary>The rules of the body of <c>confirm</c>.</summary>
public sealed class ConfirmBookingValidator : AbstractValidator<ConfirmBooking>
{
    /// <summary>Creates the validator.</summary>
    public ConfirmBookingValidator()
    {
        RuleFor(static e => e.FullName).NotEmpty().MaximumLength(CreateBookingValidator.FullNameLength);
        RuleFor(static e => e.EmailAddress).NotEmpty().EmailAddress().MaximumLength(CreateBookingValidator.EmailAddressLength);
    }
}

/// <summary>The rules of the body of <c>cancel</c>.</summary>
public sealed class CancelBookingValidator : AbstractValidator<CancelBooking>
{
    /// <summary>The longest reason.</summary>
    public const int ReasonLength = 500;

    /// <summary>Creates the validator.</summary>
    public CancelBookingValidator() => RuleFor(static e => e.Reason).MaximumLength(ReasonLength);
}
