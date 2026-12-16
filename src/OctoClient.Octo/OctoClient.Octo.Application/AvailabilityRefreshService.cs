using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Errors;
using Eolent.Kernel.Identifiers;
using Eolent.Kernel.Persistence;
using Microsoft.Extensions.Logging;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Application;

/// <summary>
/// The refresh of an option's availability: reads the supplier's availability of the option for a window of local dates (the product's today and the days after it), then makes the option's slots in
/// that window equal to the answer in one commit. A slot is matched on the supplier's availability id, so a slot that stays keeps its id. The supplier is called before any transaction starts; when
/// the call fails nothing is written and the failure is raised as a 409 problem (<see cref="OctoErrors" />).
/// </summary>
public sealed partial class AvailabilityRefreshService
{
    /// <summary>The longest window, in days.</summary>
    public const int MaxDays = 366;

    private readonly ISupplierClient _supplier;
    private readonly ISupplierSettings _settings;
    private readonly IAvailabilityMirrorStore _store;
    private readonly IUnitOfWork _unit;
    private readonly IIdGenerator _ids;
    private readonly TimeProvider _time;
    private readonly ILogger<AvailabilityRefreshService> _logger;

    /// <summary>Creates the service.</summary>
    public AvailabilityRefreshService(ISupplierClient supplier, ISupplierSettings settings, IAvailabilityMirrorStore store, IUnitOfWork unit, IIdGenerator ids, TimeProvider time, ILogger<AvailabilityRefreshService> logger)
    {
        ArgumentNullException.ThrowIfNull(supplier);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(logger);
        _supplier = supplier;
        _settings = settings;
        _store = store;
        _unit = unit;
        _ids = ids;
        _time = time;
        _logger = logger;
    }

    /// <summary>The ids of every option of the current tenant (the job refreshes each).</summary>
    public Task<IReadOnlyList<Guid>> ListOptionIdsAsync(CancellationToken cancellationToken) => _store.ListOptionIdsAsync(cancellationToken);

    /// <summary>Refreshes the option's slots in the window of <paramref name="days" /> days (the setting <c>Octo.Availability.Days</c> when null) and answers how many slots the window now has.</summary>
    /// <exception cref="EolentException">404 when the option does not exist; 409 <c>Octo.Supplier.*</c> when the supplier fails, the slots then stay as they were.</exception>
    /// <exception cref="EolentValidationException">The days are not between 1 and <see cref="MaxDays" />.</exception>
    public async Task<int> RefreshAsync(Guid optionId, int? days, CancellationToken cancellationToken)
    {
        if (days is < 1 or > MaxDays)
        {
            throw new EolentValidationException([ValidationItem.Invalid("/days")]);
        }

        var target = await _store.GetTargetAsync(optionId, cancellationToken).ConfigureAwait(false) ?? throw EolentException.NotFound();
        var length = days ?? (await _settings.GetAsync(cancellationToken).ConfigureAwait(false)).AvailabilityDays;
        var (from, to) = Window(target.TimeZone, _time.GetUtcNow(), length);

        IReadOnlyList<SupplierAvailability> answer;
        try
        {
            // Outside any transaction: the outcome is written after the call.
            answer = await _supplier.GetAvailabilityAsync(target.ProductSupplierId, target.OptionSupplierId, from, to, cancellationToken).ConfigureAwait(false);
        }
        catch (SupplierCallException exception)
        {
            LogRefreshFailed(_logger, optionId, exception.Failure, exception.SupplierError, exception.Status);
            throw OctoErrors.From(exception);
        }

        var slots = Validate(answer, from, to);
        return await _unit.ExecuteSerializableAsync(ct => ApplyAsync(optionId, from, to, slots, ct), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The window of local dates: the product's today (in its time zone; UTC when it has none or one this machine does not know) and the <paramref name="days" /> - 1 days after it.
    /// </summary>
    public static (DateOnly From, DateOnly To) Window(string? timeZone, DateTimeOffset now, int days)
    {
        var zone = TimeZoneInfo.Utc;
        if (!string.IsNullOrWhiteSpace(timeZone) && TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out var found))
        {
            zone = found;
        }

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        return (today, today.AddDays(Math.Max(days, 1) - 1));
    }

    /// <summary>The local date of a slot: the date part of its local start (<c>YYYY-MM-DD...</c>), or null when the start does not begin with one.</summary>
    public static DateOnly? LocalDateOf(string localDateTimeStart)
    {
        ArgumentNullException.ThrowIfNull(localDateTimeStart);
        return localDateTimeStart.Length >= 10 && DateOnly.TryParseExact(localDateTimeStart.AsSpan(0, 10), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    }

    // The slots of the answer that fall in the window, each with its local date. A bad answer is refused like any other, before anything is written; a slot outside the window is not ours to keep.
    private static List<(SupplierAvailability Item, DateOnly Date)> Validate(IReadOnlyList<SupplierAvailability> answer, DateOnly from, DateOnly to)
    {
        var slots = new List<(SupplierAvailability, DateOnly)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in answer)
        {
            if (item.Id.Length > CreateAvailabilitySlotValidator.SupplierIdLength || item.LocalDateTimeStart.Length > CreateAvailabilitySlotValidator.LocalDateTimeStartLength
                || LocalDateOf(item.LocalDateTimeStart) is not { } date)
            {
                throw OctoErrors.From(new SupplierCallException(SupplierFailure.Refused, "INVALID_RESPONSE", 200, "An availability whose id or start the mirror cannot keep."));
            }

            if (!seen.Add(item.Id))
            {
                throw OctoErrors.From(new SupplierCallException(SupplierFailure.Refused, "DUPLICATE_ID", 200, "The supplier listed the same availability id twice."));
            }

            if (date >= from && date <= to)
            {
                slots.Add((item, date));
            }
        }

        return slots;
    }

    private async Task<int> ApplyAsync(Guid optionId, DateOnly from, DateOnly to, List<(SupplierAvailability Item, DateOnly Date)> slots, CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        var current = (await _store.LoadWindowAsync(optionId, from, to, cancellationToken).ConfigureAwait(false)).ToDictionary(static s => s.SupplierId, StringComparer.Ordinal);
        foreach (var (item, date) in slots)
        {
            if (current.Remove(item.Id, out var slot))
            {
                if (Copy(item, date, slot))
                {
                    slot.UpdatedAt = now;
                }
            }
            else
            {
                slot = new AvailabilitySlot { Id = _ids.NewId(), ProductOptionId = optionId, SupplierId = item.Id, CreatedAt = now, UpdatedAt = now };
                Copy(item, date, slot);
                _store.Add(slot);
            }
        }

        // What the supplier no longer answers in the window is gone.
        foreach (var gone in current.Values)
        {
            _store.Remove(gone);
        }

        await _unit.CommitAsync(cancellationToken).ConfigureAwait(false);
        return slots.Count;
    }

    private static bool Copy(SupplierAvailability source, DateOnly date, AvailabilitySlot target)
    {
        var changed = false;
        void Set<T>(T current, T value, Action<T> assign)
        {
            if (!EqualityComparer<T>.Default.Equals(current, value))
            {
                assign(value);
                changed = true;
            }
        }

        Set(target.LocalDate, date, v => target.LocalDate = v);
        Set(target.LocalDateTimeStart, source.LocalDateTimeStart, v => target.LocalDateTimeStart = v);
        Set(target.LocalDateTimeEnd, Fit(source.LocalDateTimeEnd, CreateAvailabilitySlotValidator.LocalDateTimeEndLength), v => target.LocalDateTimeEnd = v);
        Set(target.AllDay, source.AllDay, v => target.AllDay = v);
        Set(target.Available, source.Available, v => target.Available = v);
        Set(target.Status, Fit(source.Status, CreateAvailabilitySlotValidator.StatusLength)!, v => target.Status = v);
        Set(target.Vacancies, source.Vacancies, v => target.Vacancies = v);
        Set(target.Capacity, source.Capacity, v => target.Capacity = v);
        return changed;
    }

    private static string? Fit(string? value, int length) => value is null || value.Length <= length ? value : value[..length];

    [LoggerMessage(Level = LogLevel.Warning, Message = "The availability refresh of option {OptionId} failed ({Failure}, supplier error {SupplierError}, status {Status}); its slots were kept as they were")]
    private static partial void LogRefreshFailed(ILogger logger, Guid optionId, SupplierFailure failure, string supplierError, int? status);
}
