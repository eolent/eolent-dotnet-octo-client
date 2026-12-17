using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Errors;
using Eolent.Kernel.Identifiers;
using Eolent.Kernel.Persistence;
using Eolent.Kernel.Settings;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Application;

/// <summary>
/// The refresh of an option's availability: the window is today in the product's time zone and the <c>days - 1</c> days after it; the option's slots in that window are replaced by what the supplier
/// answers (kept by their availability id, so a slot that stays keeps its row and the bookings that name it). A failed call changes nothing and answers <c>409</c>.
/// </summary>
public sealed class AvailabilityRefresh
{
    /// <summary>The longest window a refresh reads.</summary>
    public const int MaxDays = 366;

    private readonly ISupplierClient _supplier;
    private readonly IOctoMirrorStore _mirror;
    private readonly IProductOptionStore _options;
    private readonly IProductStore _products;
    private readonly IAvailabilitySlotStore _slots;
    private readonly ISettings _settings;
    private readonly IUnitOfWork _unit;
    private readonly IIdGenerator _ids;
    private readonly TimeProvider _time;

    /// <summary>Creates the refresh.</summary>
    public AvailabilityRefresh(ISupplierClient supplier, IOctoMirrorStore mirror, IProductOptionStore options, IProductStore products, IAvailabilitySlotStore slots, ISettings settings, IUnitOfWork unit, IIdGenerator ids, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(supplier);
        ArgumentNullException.ThrowIfNull(mirror);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(products);
        ArgumentNullException.ThrowIfNull(slots);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(time);
        _supplier = supplier;
        _mirror = mirror;
        _options = options;
        _products = products;
        _slots = slots;
        _settings = settings;
        _unit = unit;
        _ids = ids;
        _time = time;
    }

    /// <summary>Refreshes the window of one option; <paramref name="days"/> null takes the setting. Answers the number of slots the supplier sent.</summary>
    public async Task<int> RefreshAsync(Guid optionId, int? days, CancellationToken cancellationToken)
    {
        var option = await _options.GetAsync(optionId, cancellationToken).ConfigureAwait(false) ?? throw EolentException.NotFound();
        var product = await _products.GetAsync(option.ProductId, cancellationToken).ConfigureAwait(false) ?? throw EolentException.NotFound();
        var window = days ?? await _settings.GetAsync<int>(OctoSettings.AvailabilityDays, null, cancellationToken).ConfigureAwait(false);
        if (window is < 1 or > MaxDays)
        {
            throw new EolentValidationException([ValidationItem.Invalid("/days")]);
        }

        var from = Today(product.TimeZone, _time.GetUtcNow());
        var to = from.AddDays(window - 1);
        IReadOnlyList<SupplierAvailability> answer;
        try
        {
            answer = await _supplier.GetAvailabilityAsync(product.SupplierId, option.SupplierId, from, to, cancellationToken).ConfigureAwait(false);
        }
        catch (SupplierCallException failure)
        {
            throw OctoErrors.Supplier(failure);
        }

        var now = _time.GetUtcNow();
        var existing = (await _mirror.SlotsAsync(option.Id, from, to, cancellationToken).ConfigureAwait(false)).ToDictionary(static s => s.SupplierId, StringComparer.Ordinal);
        var kept = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in answer)
        {
            if (!kept.Add(source.Id))
            {
                continue;
            }

            var slot = existing.GetValueOrDefault(source.Id) ?? await _slots.FindByKeyAsync(option.Id, source.Id, cancellationToken).ConfigureAwait(false);
            if (slot is null)
            {
                slot = new AvailabilitySlot { Id = _ids.NewId(), ProductOptionId = option.Id, SupplierId = source.Id, CreatedAt = now };
                _mirror.Add(slot);
            }

            slot.LocalDateTimeStart = source.LocalDateTimeStart;
            slot.LocalDateTimeEnd = source.LocalDateTimeEnd;
            slot.LocalDate = LocalDate(source.LocalDateTimeStart, from);
            slot.Status = source.Status;
            slot.Vacancies = source.Vacancies;
            slot.Capacity = source.Capacity;
            slot.Available = source.Available;
            slot.UpdatedAt = now;
        }

        foreach (var stale in existing.Values.Where(s => !kept.Contains(s.SupplierId)))
        {
            _mirror.Remove(stale);
        }

        await _unit.CommitAsync(cancellationToken).ConfigureAwait(false);
        return kept.Count;
    }

    /// <summary>Today in the time zone (an IANA name); UTC when the zone is missing or unknown.</summary>
    public static DateOnly Today(string? timeZone, DateTimeOffset now)
    {
        var zone = TimeZoneInfo.Utc;
        if (!string.IsNullOrWhiteSpace(timeZone) && TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out var found))
        {
            zone = found;
        }

        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
    }

    /// <summary>The local date of a start as the supplier sends it (<c>2026-12-20T09:00:00+01:00</c>): its first ten characters, not converted.</summary>
    public static DateOnly LocalDate(string localDateTime, DateOnly fallback)
        => localDateTime is { Length: >= 10 } && DateOnly.TryParseExact(localDateTime[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : fallback;
}
