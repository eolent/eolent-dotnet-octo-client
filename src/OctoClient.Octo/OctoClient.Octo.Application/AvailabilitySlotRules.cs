using System;
using FluentValidation;

namespace OctoClient.Octo.Application;

/// <summary>What a client sends to create one AvailabilitySlot.</summary>
/// <param name="SupplierId">The supplierId.</param>
/// <param name="ProductOptionId">The productOptionId.</param>
/// <param name="LocalDate">The localDate.</param>
/// <param name="LocalDateTimeStart">The localDateTimeStart.</param>
/// <param name="LocalDateTimeEnd">The localDateTimeEnd.</param>
/// <param name="AllDay">The allDay.</param>
/// <param name="Available">The available.</param>
/// <param name="Status">The status.</param>
/// <param name="Vacancies">The vacancies.</param>
/// <param name="Capacity">The capacity.</param>
public sealed record CreateAvailabilitySlot(string SupplierId, Guid? ProductOptionId, DateOnly? LocalDate, string LocalDateTimeStart, string? LocalDateTimeEnd, bool? AllDay, bool? Available, string Status, int? Vacancies, int? Capacity);

/// <summary>What a client sends to change one AvailabilitySlot: a JSON Merge Patch, so an absent property is left alone.</summary>
public sealed class UpdateAvailabilitySlot
{
    /// <summary>The new supplierId, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public string? SupplierId { get; init; }

    /// <summary>The new productOptionId, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public Guid? ProductOptionId { get; init; }

    /// <summary>The new localDate, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public DateOnly? LocalDate { get; init; }

    /// <summary>The new localDateTimeStart, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public string? LocalDateTimeStart { get; init; }

    /// <summary>The new localDateTimeEnd, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public string? LocalDateTimeEnd { get; init; }

    /// <summary>The new allDay, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public bool? AllDay { get; init; }

    /// <summary>The new available, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public bool? Available { get; init; }

    /// <summary>The new status, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public string? Status { get; init; }

    /// <summary>The new vacancies, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public int? Vacancies { get; init; }

    /// <summary>The new capacity, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public int? Capacity { get; init; }

    /// <summary>The wire names of the properties that were sent as null: they clear an optional field.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public System.Collections.Generic.IReadOnlySet<string> Cleared { get; init; } = new System.Collections.Generic.HashSet<string>();
}

/// <summary>The rules of a new AvailabilitySlot. They live here, in one place, and the bridge turns a failure into the validation error of the error format.</summary>
public sealed class CreateAvailabilitySlotValidator : AbstractValidator<CreateAvailabilitySlot>
{
    /// <summary>The longest supplierId.</summary>
    public const int SupplierIdLength = 200;

    /// <summary>The longest localDateTimeStart.</summary>
    public const int LocalDateTimeStartLength = 40;

    /// <summary>The longest localDateTimeEnd.</summary>
    public const int LocalDateTimeEndLength = 40;

    /// <summary>The longest status.</summary>
    public const int StatusLength = 40;

    /// <summary>Creates the validator.</summary>
    public CreateAvailabilitySlotValidator()
    {
        RuleFor(static e => e.SupplierId).NotEmpty().MaximumLength(SupplierIdLength);
        RuleFor(static e => e.ProductOptionId).NotNull().NotEqual(Guid.Empty);
        RuleFor(static e => e.LocalDate).NotNull();
        RuleFor(static e => e.LocalDateTimeStart).NotEmpty().MaximumLength(LocalDateTimeStartLength);
        RuleFor(static e => e.LocalDateTimeEnd).MaximumLength(LocalDateTimeEndLength);
        RuleFor(static e => e.Status).NotEmpty().MaximumLength(StatusLength);
    }
}

/// <summary>The same rules for a change.</summary>
public sealed class UpdateAvailabilitySlotValidator : AbstractValidator<UpdateAvailabilitySlot>
{
    /// <summary>Creates the validator.</summary>
    public UpdateAvailabilitySlotValidator()
    {
        When(static e => e.SupplierId is not null, () => RuleFor(static e => e.SupplierId!).NotEmpty().MaximumLength(CreateAvailabilitySlotValidator.SupplierIdLength));
        RuleFor(static e => e.ProductOptionId).NotEqual(Guid.Empty);
        When(static e => e.LocalDateTimeStart is not null, () => RuleFor(static e => e.LocalDateTimeStart!).NotEmpty().MaximumLength(CreateAvailabilitySlotValidator.LocalDateTimeStartLength));
        RuleFor(static e => e.LocalDateTimeEnd).MaximumLength(CreateAvailabilitySlotValidator.LocalDateTimeEndLength);
        When(static e => e.Status is not null, () => RuleFor(static e => e.Status!).NotEmpty().MaximumLength(CreateAvailabilitySlotValidator.StatusLength));
    }
}
