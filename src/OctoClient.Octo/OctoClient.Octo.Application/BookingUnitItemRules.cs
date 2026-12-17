using System;
using FluentValidation;

namespace OctoClient.Octo.Application;

/// <summary>What a client sends to create one BookingUnitItem.</summary>
/// <param name="UnitType">The unitType.</param>
/// <param name="BookingId">The bookingId.</param>
/// <param name="ProductUnitId">The productUnitId.</param>
public sealed record CreateBookingUnitItem(string? UnitType, Guid? BookingId, Guid? ProductUnitId);

/// <summary>What a client sends to change one BookingUnitItem: a JSON Merge Patch, so an absent property is left alone.</summary>
public sealed class UpdateBookingUnitItem
{
    /// <summary>The new unitType, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public string? UnitType { get; init; }

    /// <summary>The new bookingId, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public Guid? BookingId { get; init; }

    /// <summary>The new productUnitId, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public Guid? ProductUnitId { get; init; }

    /// <summary>The wire names of the properties that were sent as null: they clear an optional field.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public System.Collections.Generic.IReadOnlySet<string> Cleared { get; init; } = new System.Collections.Generic.HashSet<string>();
}

/// <summary>The rules of a new BookingUnitItem. They live here, in one place, and the bridge turns a failure into the validation error of the error format.</summary>
public sealed class CreateBookingUnitItemValidator : AbstractValidator<CreateBookingUnitItem>
{
    /// <summary>The longest unitType.</summary>
    public const int UnitTypeLength = 50;

    /// <summary>Creates the validator.</summary>
    public CreateBookingUnitItemValidator()
    {
        RuleFor(static e => e.UnitType).MaximumLength(UnitTypeLength);
        RuleFor(static e => e.BookingId).NotNull().NotEqual(Guid.Empty);
        RuleFor(static e => e.ProductUnitId).NotNull().NotEqual(Guid.Empty);
    }
}

/// <summary>The same rules for a change.</summary>
public sealed class UpdateBookingUnitItemValidator : AbstractValidator<UpdateBookingUnitItem>
{
    /// <summary>Creates the validator.</summary>
    public UpdateBookingUnitItemValidator()
    {
        RuleFor(static e => e.UnitType).MaximumLength(CreateBookingUnitItemValidator.UnitTypeLength);
        RuleFor(static e => e.BookingId).NotEqual(Guid.Empty);
        RuleFor(static e => e.ProductUnitId).NotEqual(Guid.Empty);
    }
}
