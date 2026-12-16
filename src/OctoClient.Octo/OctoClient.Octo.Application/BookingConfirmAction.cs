using System;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Validation;
using FluentValidation;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Application;

/// <summary>What a client sends to confirm a Booking.</summary>
/// <param name="FullName">The fullName.</param>
/// <param name="EmailAddress">The emailAddress.</param>
public sealed record BookingConfirmRequest(string FullName, string EmailAddress);

/// <summary>The rules of the request.</summary>
public sealed class BookingConfirmRequestValidator : AbstractValidator<BookingConfirmRequest>
{
    /// <summary>Creates the validator.</summary>
    public BookingConfirmRequestValidator()
    {
        RuleFor(static r => r.FullName).NotEmpty().MaximumLength(200);
        RuleFor(static r => r.EmailAddress).NotEmpty().MaximumLength(200);
    }
}

/// <summary>
/// The action confirm of a Booking (<c>POST /api/v1/bookings/{id}/actions/confirm</c>, permission <c>Octo.Bookings.Confirm</c>). Write what it does in
/// <see cref="RunAsync"/>: change the Booking (and call another module or an outside service through its interface), then commit once through the unit of work, so validation, events and the
/// audit apply. A refusal is an <c>EolentException</c> with a code of the module's manifest (<c>errors</c>).
/// </summary>
public sealed class BookingConfirmAction
{
    private readonly BookingWorkflow _work;

    /// <summary>Creates the action.</summary>
    public BookingConfirmAction(BookingWorkflow work)
    {
        ArgumentNullException.ThrowIfNull(work);
        _work = work;
    }

    /// <summary>Runs the action on a loaded Booking of the current tenant.</summary>
    public async Task<Booking> RunAsync(Booking entity, BookingConfirmRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(request);
        new BookingConfirmRequestValidator().Validate(request).ThrowIfInvalid();
        return await _work.ConfirmAsync(entity, request.FullName, request.EmailAddress, cancellationToken).ConfigureAwait(false);
    }
}
