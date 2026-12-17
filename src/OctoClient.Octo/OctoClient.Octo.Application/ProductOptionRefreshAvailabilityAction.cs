using System;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Validation;
using FluentValidation;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Application;

/// <summary>What a client sends to refresh-availability a ProductOption.</summary>
/// <param name="Days">The days.</param>
public sealed record ProductOptionRefreshAvailabilityRequest(int? Days);

/// <summary>The rules of the request.</summary>
public sealed class ProductOptionRefreshAvailabilityRequestValidator : AbstractValidator<ProductOptionRefreshAvailabilityRequest>
{
    /// <summary>Creates the validator.</summary>
    public ProductOptionRefreshAvailabilityRequestValidator()
    {
        RuleFor(static r => r.Days).InclusiveBetween(1, AvailabilityRefresh.MaxDays);
    }
}

/// <summary>What the action refresh-availability answers. Add the properties it answers with.</summary>
/// <param name="Slots">The number of slots the supplier sent for the window.</param>
public sealed record RefreshAvailabilityResult(int Slots);

/// <summary>
/// The action refresh-availability of a ProductOption (<c>POST /api/v1/productoptions/{id}/actions/refresh-availability</c>, permission <c>Octo.ProductOptions.RefreshAvailability</c>). Write what it does in
/// <see cref="RunAsync"/>: change the ProductOption (and call another module or an outside service through its interface), then commit once through the unit of work, so validation, events and the
/// audit apply. A refusal is an <c>EolentException</c> with a code of the module's manifest (<c>errors</c>).
/// </summary>
public sealed class ProductOptionRefreshAvailabilityAction
{
    private readonly AvailabilityRefresh _work;

    /// <summary>Creates the action.</summary>
    public ProductOptionRefreshAvailabilityAction(AvailabilityRefresh work)
    {
        ArgumentNullException.ThrowIfNull(work);
        _work = work;
    }

    /// <summary>Runs the action on a loaded ProductOption of the current tenant.</summary>
    public async Task<RefreshAvailabilityResult> RunAsync(ProductOption entity, ProductOptionRefreshAvailabilityRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(request);
        new ProductOptionRefreshAvailabilityRequestValidator().Validate(request).ThrowIfInvalid();
        var slots = await _work.RefreshAsync(entity.Id, request.Days, cancellationToken).ConfigureAwait(false);
        return new RefreshAvailabilityResult(slots);
    }
}
