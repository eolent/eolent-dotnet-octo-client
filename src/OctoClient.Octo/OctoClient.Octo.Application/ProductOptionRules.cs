using System;
using FluentValidation;

namespace OctoClient.Octo.Application;

/// <summary>What a client sends to create one ProductOption.</summary>
/// <param name="Name">The name.</param>
/// <param name="SupplierId">The supplierId.</param>
/// <param name="ProductId">The productId.</param>
/// <param name="InternalName">The internalName.</param>
/// <param name="IsDefault">The isDefault.</param>
public sealed record CreateProductOption(string? Name, string SupplierId, Guid? ProductId, string? InternalName, bool? IsDefault);

/// <summary>What a client sends to change one ProductOption: a JSON Merge Patch, so an absent property is left alone.</summary>
public sealed class UpdateProductOption
{
    /// <summary>The new name, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public string? Name { get; init; }

    /// <summary>The new supplierId, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public string? SupplierId { get; init; }

    /// <summary>The new productId, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public Guid? ProductId { get; init; }

    /// <summary>The new internalName, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public string? InternalName { get; init; }

    /// <summary>The new isDefault, or null to leave it alone (to clear it, send null: it is then in <see cref="Cleared"/>).</summary>
    public bool? IsDefault { get; init; }

    /// <summary>The wire names of the properties that were sent as null: they clear an optional field.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public System.Collections.Generic.IReadOnlySet<string> Cleared { get; init; } = new System.Collections.Generic.HashSet<string>();
}

/// <summary>The rules of a new ProductOption. They live here, in one place, and the bridge turns a failure into the validation error of the error format.</summary>
public sealed class CreateProductOptionValidator : AbstractValidator<CreateProductOption>
{
    /// <summary>The longest name.</summary>
    public const int NameLength = 400;

    /// <summary>The longest supplierId.</summary>
    public const int SupplierIdLength = 200;

    /// <summary>The longest internalName.</summary>
    public const int InternalNameLength = 400;

    /// <summary>Creates the validator.</summary>
    public CreateProductOptionValidator()
    {
        RuleFor(static e => e.Name).MaximumLength(NameLength);
        RuleFor(static e => e.SupplierId).NotEmpty().MaximumLength(SupplierIdLength);
        RuleFor(static e => e.ProductId).NotNull().NotEqual(Guid.Empty);
        RuleFor(static e => e.InternalName).MaximumLength(InternalNameLength);
    }
}

/// <summary>The same rules for a change.</summary>
public sealed class UpdateProductOptionValidator : AbstractValidator<UpdateProductOption>
{
    /// <summary>Creates the validator.</summary>
    public UpdateProductOptionValidator()
    {
        RuleFor(static e => e.Name).MaximumLength(CreateProductOptionValidator.NameLength);
        When(static e => e.SupplierId is not null, () => RuleFor(static e => e.SupplierId!).NotEmpty().MaximumLength(CreateProductOptionValidator.SupplierIdLength));
        RuleFor(static e => e.ProductId).NotEqual(Guid.Empty);
        RuleFor(static e => e.InternalName).MaximumLength(CreateProductOptionValidator.InternalNameLength);
    }
}
