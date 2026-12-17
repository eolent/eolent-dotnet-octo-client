using System;
using FluentValidation;

namespace OctoClient.Octo.Application;

/// <summary>What a client sends to create one ProductUnit.</summary>
/// <param name="Name">The name.</param>
/// <param name="SupplierId">The supplierId.</param>
/// <param name="ProductOptionId">The productOptionId.</param>
/// <param name="Type">The type.</param>
public sealed record CreateProductUnit(string Name, string SupplierId, Guid? ProductOptionId, string? Type);

/// <summary>What a client sends to change one ProductUnit: a JSON Merge Patch, so an absent property is left alone.</summary>
public sealed class UpdateProductUnit
{
    /// <summary>The new name, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public string? Name { get; init; }

    /// <summary>The new supplierId, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public string? SupplierId { get; init; }

    /// <summary>The new productOptionId, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public Guid? ProductOptionId { get; init; }

    /// <summary>The new type, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public string? Type { get; init; }

    /// <summary>The wire names of the properties that were sent as null: they clear an optional field.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public System.Collections.Generic.IReadOnlySet<string> Cleared { get; init; } = new System.Collections.Generic.HashSet<string>();
}

/// <summary>The rules of a new ProductUnit. They live here, in one place, and the bridge turns a failure into the validation error of the error format.</summary>
public sealed class CreateProductUnitValidator : AbstractValidator<CreateProductUnit>
{
    /// <summary>The longest name.</summary>
    public const int NameLength = 200;

    /// <summary>The longest supplierId.</summary>
    public const int SupplierIdLength = 200;

    /// <summary>The longest type.</summary>
    public const int TypeLength = 50;

    /// <summary>Creates the validator.</summary>
    public CreateProductUnitValidator()
    {
        RuleFor(static e => e.Name).NotEmpty().MaximumLength(NameLength);
        RuleFor(static e => e.SupplierId).NotEmpty().MaximumLength(SupplierIdLength);
        RuleFor(static e => e.ProductOptionId).NotNull().NotEqual(Guid.Empty);
        RuleFor(static e => e.Type).MaximumLength(TypeLength);
    }
}

/// <summary>The same rules for a change.</summary>
public sealed class UpdateProductUnitValidator : AbstractValidator<UpdateProductUnit>
{
    /// <summary>Creates the validator.</summary>
    public UpdateProductUnitValidator()
    {
        When(static e => e.Name is not null, () => RuleFor(static e => e.Name!).NotEmpty().MaximumLength(CreateProductUnitValidator.NameLength));
        When(static e => e.SupplierId is not null, () => RuleFor(static e => e.SupplierId!).NotEmpty().MaximumLength(CreateProductUnitValidator.SupplierIdLength));
        RuleFor(static e => e.ProductOptionId).NotEqual(Guid.Empty);
        RuleFor(static e => e.Type).MaximumLength(CreateProductUnitValidator.TypeLength);
    }
}
