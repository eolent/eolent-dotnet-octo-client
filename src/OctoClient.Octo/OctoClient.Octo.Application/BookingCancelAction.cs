using System;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Validation;
using FluentValidation;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Application;

/// <summary>What a client sends to cancel a Booking.</summary>
/// <param name="Reason">The reason.</param>
public sealed record BookingCancelRequest(string? Reason);

/// <summary>The rules of the request.</summary>
public sealed class BookingCancelRequestValidator : AbstractValidator<BookingCancelRequest>
{
    /// <summary>Creates the validator.</summary>
    public BookingCancelRequestValidator()
    {
        RuleFor(static r => r.Reason).MaximumLength(500);
    }
}

/// <summary>
/// The action cancel of a Booking (<c>POST /api/v1/bookings/{id}/actions/cancel</c>, permission <c>Octo.Bookings.Cancel</c>). Write what it does in
/// <see cref="RunAsync"/>: change the Booking (and call another module or an outside service through its interface), then commit once through the unit of work, so validation, events and the
/// audit apply. A refusal is an <c>EolentException</c> with a code of the module's manifest (<c>errors</c>).
/// </summary>
public sealed class BookingCancelAction
{
    private readonly BookingWorkflow _work;

    /// <summary>Creates the action.</summary>
    public BookingCancelAction(BookingWorkflow work)
    {
        ArgumentNullException.ThrowIfNull(work);
        _work = work;
    }

    /// <summary>Runs the action on a loaded Booking of the current tenant.</summary>
    public async Task<Booking> RunAsync(Booking entity, BookingCancelRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(request);
        new BookingCancelRequestValidator().Validate(request).ThrowIfInvalid();
        return await _work.CancelAsync(entity, request.Reason, cancellationToken).ConfigureAwait(false);
    }
}
