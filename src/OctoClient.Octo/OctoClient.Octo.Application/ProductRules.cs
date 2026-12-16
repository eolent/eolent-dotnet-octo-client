using FluentValidation;

namespace OctoClient.Octo.Application;

/// <summary>What a client sends to create one Product.</summary>
/// <param name="Name">The name.</param>
/// <param name="SupplierId">The supplierId.</param>
/// <param name="InternalName">The internalName.</param>
/// <param name="TimeZone">The timeZone.</param>
/// <param name="DefaultCurrency">The defaultCurrency.</param>
/// <param name="AvailabilityType">The availabilityType.</param>
public sealed record CreateProduct(string Name, string SupplierId, string? InternalName, string? TimeZone, string? DefaultCurrency, string? AvailabilityType);

/// <summary>What a client sends to change one Product: a JSON Merge Patch, so an absent property is left alone.</summary>
public sealed class UpdateProduct
{
    /// <summary>The new name, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public string? Name { get; init; }

    /// <summary>The new supplierId, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public string? SupplierId { get; init; }

    /// <summary>The new internalName, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public string? InternalName { get; init; }

    /// <summary>The new timeZone, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public string? TimeZone { get; init; }

    /// <summary>The new defaultCurrency, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public string? DefaultCurrency { get; init; }

    /// <summary>The new availabilityType, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public string? AvailabilityType { get; init; }

    /// <summary>The wire names of the properties that were sent as null: they clear an optional field.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public System.Collections.Generic.IReadOnlySet<string> Cleared { get; init; } = new System.Collections.Generic.HashSet<string>();
}

/// <summary>The rules of a new Product. They live here, in one place, and the bridge turns a failure into the validation error of the error format.</summary>
public sealed class CreateProductValidator : AbstractValidator<CreateProduct>
{
    /// <summary>The longest name.</summary>
    public const int NameLength = 400;

    /// <summary>The longest supplierId.</summary>
    public const int SupplierIdLength = 200;

    /// <summary>The longest internalName.</summary>
    public const int InternalNameLength = 400;

    /// <summary>The longest timeZone.</summary>
    public const int TimeZoneLength = 100;

    /// <summary>The longest defaultCurrency.</summary>
    public const int DefaultCurrencyLength = 3;

    /// <summary>The longest availabilityType.</summary>
    public const int AvailabilityTypeLength = 50;

    /// <summary>Creates the validator.</summary>
    public CreateProductValidator()
    {
        RuleFor(static e => e.Name).NotEmpty().MaximumLength(NameLength);
        RuleFor(static e => e.SupplierId).NotEmpty().MaximumLength(SupplierIdLength);
        RuleFor(static e => e.InternalName).MaximumLength(InternalNameLength);
        RuleFor(static e => e.TimeZone).MaximumLength(TimeZoneLength);
        RuleFor(static e => e.DefaultCurrency).MaximumLength(DefaultCurrencyLength);
        RuleFor(static e => e.AvailabilityType).MaximumLength(AvailabilityTypeLength);
    }
}

/// <summary>The same rules for a change.</summary>
public sealed class UpdateProductValidator : AbstractValidator<UpdateProduct>
{
    /// <summary>Creates the validator.</summary>
    public UpdateProductValidator()
    {
        When(static e => e.Name is not null, () => RuleFor(static e => e.Name!).NotEmpty().MaximumLength(CreateProductValidator.NameLength));
        When(static e => e.SupplierId is not null, () => RuleFor(static e => e.SupplierId!).NotEmpty().MaximumLength(CreateProductValidator.SupplierIdLength));
        RuleFor(static e => e.InternalName).MaximumLength(CreateProductValidator.InternalNameLength);
        RuleFor(static e => e.TimeZone).MaximumLength(CreateProductValidator.TimeZoneLength);
        RuleFor(static e => e.DefaultCurrency).MaximumLength(CreateProductValidator.DefaultCurrencyLength);
        RuleFor(static e => e.AvailabilityType).MaximumLength(CreateProductValidator.AvailabilityTypeLength);
    }
}
