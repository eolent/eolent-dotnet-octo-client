using System;
using FluentValidation;

namespace OctoClient.Octo.Application;

/// <summary>What a client sends to create one ProductUnit.</summary>
/// <param name="InternalName">The internalName.</param>
/// <param name="SupplierId">The supplierId.</param>
/// <param name="ProductOptionId">The productOptionId.</param>
/// <param name="Type">The type.</param>
/// <param name="Reference">The reference.</param>
public sealed record CreateProductUnit(string? InternalName, string SupplierId, Guid? ProductOptionId, string? Type, string? Reference);

/// <summary>What a client sends to change one ProductUnit: a JSON Merge Patch, so an absent property is left alone.</summary>
public sealed class UpdateProductUnit
{
    /// <summary>The new internalName, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public string? InternalName { get; init; }

    /// <summary>The new supplierId, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public string? SupplierId { get; init; }

    /// <summary>The new productOptionId, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public Guid? ProductOptionId { get; init; }

    /// <summary>The new type, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public string? Type { get; init; }

    /// <summary>The new reference, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public string? Reference { get; init; }

    /// <summary>The wire names of the properties that were sent as null: they clear an optional field.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public System.Collections.Generic.IReadOnlySet<string> Cleared { get; init; } = new System.Collections.Generic.HashSet<string>();
}

/// <summary>The rules of a new ProductUnit. They live here, in one place, and the bridge turns a failure into the validation error of the error format.</summary>
public sealed class CreateProductUnitValidator : AbstractValidator<CreateProductUnit>
{
    /// <summary>The longest internalName.</summary>
    public const int InternalNameLength = 400;

    /// <summary>The longest supplierId.</summary>
    public const int SupplierIdLength = 200;

    /// <summary>The longest type.</summary>
    public const int TypeLength = 50;

    /// <summary>The longest reference.</summary>
    public const int ReferenceLength = 400;

    /// <summary>Creates the validator.</summary>
    public CreateProductUnitValidator()
    {
        RuleFor(static e => e.InternalName).MaximumLength(InternalNameLength);
        RuleFor(static e => e.SupplierId).NotEmpty().MaximumLength(SupplierIdLength);
        RuleFor(static e => e.ProductOptionId).NotNull().NotEqual(Guid.Empty);
        RuleFor(static e => e.Type).MaximumLength(TypeLength);
        RuleFor(static e => e.Reference).MaximumLength(ReferenceLength);
    }
}

/// <summary>The same rules for a change.</summary>
public sealed class UpdateProductUnitValidator : AbstractValidator<UpdateProductUnit>
{
    /// <summary>Creates the validator.</summary>
    public UpdateProductUnitValidator()
    {
        RuleFor(static e => e.InternalName).MaximumLength(CreateProductUnitValidator.InternalNameLength);
        When(static e => e.SupplierId is not null, () => RuleFor(static e => e.SupplierId!).NotEmpty().MaximumLength(CreateProductUnitValidator.SupplierIdLength));
        RuleFor(static e => e.ProductOptionId).NotEqual(Guid.Empty);
        RuleFor(static e => e.Type).MaximumLength(CreateProductUnitValidator.TypeLength);
        RuleFor(static e => e.Reference).MaximumLength(CreateProductUnitValidator.ReferenceLength);
    }
}
