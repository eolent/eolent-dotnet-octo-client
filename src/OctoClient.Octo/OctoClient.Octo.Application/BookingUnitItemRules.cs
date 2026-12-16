using System;
using FluentValidation;

namespace OctoClient.Octo.Application;

/// <summary>What a client sends to add a unit to a draft booking: the supplier's unit id is copied from the unit.</summary>
/// <param name="BookingId">The bookingId.</param>
/// <param name="ProductUnitId">The productUnitId.</param>
public sealed record CreateBookingUnitItem(Guid? BookingId, Guid? ProductUnitId);

/// <summary>The rules of a new BookingUnitItem. They live here, in one place, and the bridge turns a failure into the validation error of the error format.</summary>
public sealed class CreateBookingUnitItemValidator : AbstractValidator<CreateBookingUnitItem>
{
    /// <summary>The longest supplierUnitId.</summary>
    public const int SupplierUnitIdLength = 200;

    /// <summary>Creates the validator.</summary>
    public CreateBookingUnitItemValidator()
    {
        RuleFor(static e => e.BookingId).NotNull().NotEqual(Guid.Empty);
        RuleFor(static e => e.ProductUnitId).NotNull().NotEqual(Guid.Empty);
    }
}
