using System;
using System.Collections.Generic;
using FluentValidation;

namespace OctoClient.Octo.Application;

/// <summary>What a client sends to create one Booking.</summary>
/// <param name="ResellerReference">The resellerReference.</param>
/// <param name="AvailabilitySlotId">The availabilitySlotId.</param>
public sealed record CreateBooking(string? ResellerReference, Guid? AvailabilitySlotId);

/// <summary>What a client sends to change one Booking: a JSON Merge Patch, so an absent property is left alone.</summary>
public sealed class UpdateBooking
{
    /// <summary>The new resellerReference, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public string? ResellerReference { get; init; }

    /// <summary>The new availabilitySlotId, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public Guid? AvailabilitySlotId { get; init; }

    /// <summary>The wire names of the properties that were sent as null: they clear an optional field.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public System.Collections.Generic.IReadOnlySet<string> Cleared { get; init; } = new System.Collections.Generic.HashSet<string>();
}

/// <summary>The rules of a new Booking. They live here, in one place, and the bridge turns a failure into the validation error of the error format.</summary>
public sealed class CreateBookingValidator : AbstractValidator<CreateBooking>
{
    /// <summary>The longest resellerReference.</summary>
    public const int ResellerReferenceLength = 100;

    /// <summary>The longest uuid.</summary>
    public const int UuidLength = 36;

    /// <summary>The longest status.</summary>
    public const int StatusLength = 20;

    /// <summary>The codes a status takes: a fixed list the code relies on. Renaming or removing one is a change of the code and of the rows (a migration that updates them).</summary>
    public static readonly IReadOnlyList<string> StatusValues = ["Draft", "OnHold", "Confirmed", "Cancelled", "Expired", "Failed", "Unknown"];

    /// <summary>The status of a new row whose create names none.</summary>
    public const string StatusDefault = "Draft";

    /// <summary>The longest supplierStatus.</summary>
    public const int SupplierStatusLength = 30;

    /// <summary>The longest supplierReference.</summary>
    public const int SupplierReferenceLength = 200;

    /// <summary>The longest lastError.</summary>
    public const int LastErrorLength = 1000;

    /// <summary>The longest contactFullName.</summary>
    public const int ContactFullNameLength = 200;

    /// <summary>The longest contactEmailAddress.</summary>
    public const int ContactEmailAddressLength = 200;

    /// <summary>Creates the validator.</summary>
    public CreateBookingValidator()
    {
        RuleFor(static e => e.ResellerReference).MaximumLength(ResellerReferenceLength);
        RuleFor(static e => e.AvailabilitySlotId).NotNull().NotEqual(Guid.Empty);
    }
}

/// <summary>The same rules for a change.</summary>
public sealed class UpdateBookingValidator : AbstractValidator<UpdateBooking>
{
    /// <summary>Creates the validator.</summary>
    public UpdateBookingValidator()
    {
        RuleFor(static e => e.ResellerReference).MaximumLength(CreateBookingValidator.ResellerReferenceLength);
        RuleFor(static e => e.AvailabilitySlotId).NotEqual(Guid.Empty);
    }
}
