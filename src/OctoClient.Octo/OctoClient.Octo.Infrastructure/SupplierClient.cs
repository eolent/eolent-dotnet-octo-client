using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Http;
using OctoClient.Octo.Application;

namespace OctoClient.Octo.Infrastructure;

/// <summary>
/// The client of the OCTO supplier, registered with <c>AddEolentHttpClient</c>: timeouts, retries of safe calls only (GET; a POST is never repeated), a circuit breaker and logs without headers come from
/// there (docs/integrations.md). The base address is the setting <c>Octo.Supplier.BaseAddress</c>, read for each request; the key (<c>Octo.Supplier.ApiKey</c>, a secret setting) is added by the kernel
/// as <c>Authorization: Bearer</c> to the base address only: this code never reads or sends it. This code adds <c>Octo-Capabilities</c> and, in test mode, <c>Octo-Env: test</c>, from the settings.
/// Every failure is a <see cref="SupplierCallException" />.
/// </summary>
public sealed class SupplierClient(HttpClient http, ISupplierSettings settings) : ISupplierClient
{
    /// <summary>The client's name in logs and metrics.</summary>
    public const string Name = "Octo.Supplier";

    /// <summary>The setting with the base address.</summary>
    public const string BaseAddressSetting = "Octo.Supplier.BaseAddress";

    /// <summary>The secret setting with the API key; the kernel sends it (sent as Authorization: Bearer) to the base address only.</summary>
    public const string ApiKeySetting = "Octo.Supplier.ApiKey";

    /// <summary>The largest page OCTO serves.</summary>
    public const int PageSize = 100;

    // A supplier that keeps sending a cursor would hold the sync for ever: 1000 pages are 100 000 products.
    private const int MaxPages = 1000;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <inheritdoc />
    public async Task<IReadOnlyList<SupplierProduct>> GetProductsAsync(CancellationToken cancellationToken)
    {
        var connection = await settings.GetAsync(cancellationToken).ConfigureAwait(false);
        var products = new List<SupplierProduct>();
        string? cursor = null;
        for (var page = 0; page < MaxPages; page++)
        {
            var path = "products?limit=" + PageSize + (cursor is null ? string.Empty : CursorQuery(cursor));
            var (body, next) = await GetAsync<List<ProductDto>>(path, connection, cancellationToken).ConfigureAwait(false);
            products.AddRange(body.Select(Map));
            if (string.IsNullOrEmpty(next))
            {
                return products;
            }

            cursor = next;
        }

        throw new SupplierCallException(SupplierFailure.Refused, "TOO_MANY_PAGES", 200, "The supplier kept sending Octo-Next-Page.");
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SupplierAvailability>> GetAvailabilityAsync(string productId, string optionId, DateOnly firstDate, DateOnly lastDate, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(productId);
        ArgumentException.ThrowIfNullOrEmpty(optionId);
        var connection = await settings.GetAsync(cancellationToken).ConfigureAwait(false);
        var query = new AvailabilityQueryDto(productId, optionId, firstDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), lastDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        using var request = new HttpRequestMessage(HttpMethod.Post, "availability") { Content = JsonContent.Create(query, options: Json) };

        // A query: OCTO documents it as changing nothing, so a transient failure may repeat it (never so for POST /bookings).
        request.SetRetryable();
        var (body, _) = await SendAsync<List<AvailabilityDto>>(request, connection, cancellationToken).ConfigureAwait(false);
        return [.. body.Select(Map)];
    }

    /// <inheritdoc />
    public async Task<SupplierBooking> ReserveAsync(SupplierReservation reservation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        var body = new ReservationDto(reservation.Uuid, reservation.ProductId, reservation.OptionId, reservation.AvailabilityId, [.. reservation.UnitIds.Select(static u => new UnitItemDto(u))], reservation.ResellerReference);

        // Not SetRetryable: a POST /bookings whose answer was lost may have made the booking, so it is never repeated (brief, decision 5).
        return await SendBookingAsync(HttpMethod.Post, "bookings", body, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<SupplierBooking> ConfirmAsync(Guid uuid, string fullName, string emailAddress, string? resellerReference, CancellationToken cancellationToken)
        => SendBookingAsync(HttpMethod.Post, BookingPath(uuid) + "/confirm", new ConfirmDto(resellerReference, new ContactDto(fullName, emailAddress)), cancellationToken);

    /// <inheritdoc />
    public Task<SupplierBooking> CancelAsync(Guid uuid, string? reason, CancellationToken cancellationToken)
        => SendBookingAsync(HttpMethod.Post, BookingPath(uuid) + "/cancel", new CancelDto(reason), cancellationToken);

    /// <inheritdoc />
    public Task<SupplierBooking> ExtendAsync(Guid uuid, CancellationToken cancellationToken)
        => SendBookingAsync(HttpMethod.Post, BookingPath(uuid) + "/extend", new ExtendDto(), cancellationToken);

    /// <inheritdoc />
    public Task<SupplierBooking> GetBookingAsync(Guid uuid, CancellationToken cancellationToken)
        => SendBookingAsync(HttpMethod.Get, BookingPath(uuid), null, cancellationToken);

    private static string BookingPath(Guid uuid) => "bookings/" + uuid.ToString("D", CultureInfo.InvariantCulture);

    private async Task<SupplierBooking> SendBookingAsync(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        var connection = await settings.GetAsync(cancellationToken).ConfigureAwait(false);
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType(), options: Json);
        }

        var (answer, _) = await SendAsync<BookingDto>(request, connection, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrEmpty(answer.Status))
        {
            throw new SupplierCallException(SupplierFailure.Refused, "INVALID_RESPONSE", 200, "A booking without a status.");
        }

        return new SupplierBooking(answer.Uuid, answer.Status, answer.SupplierReference, answer.UtcExpiresAt);
    }

    private async Task<(T Body, string? NextPage)> GetAsync<T>(string path, SupplierConnection connection, CancellationToken cancellationToken)
        where T : class
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        return await SendAsync<T>(request, connection, cancellationToken).ConfigureAwait(false);
    }

    private async Task<(T Body, string? NextPage)> SendAsync<T>(HttpRequestMessage request, SupplierConnection connection, CancellationToken cancellationToken)
        where T : class
    {
        AddHeaders(request, connection);
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (Classify(exception, cancellationToken) is { } failure)
        {
            throw failure;
        }

        using (response)
        {
            string text;
            try
            {
                text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (Classify(exception, cancellationToken) is { } failure)
            {
                throw failure;
            }

            var status = (int)response.StatusCode;
            if (!response.IsSuccessStatusCode)
            {
                throw Refusal(status, text);
            }

            T? body;
            try
            {
                body = JsonSerializer.Deserialize<T>(text, Json);
            }
            catch (JsonException exception)
            {
                throw new SupplierCallException(SupplierFailure.Refused, "INVALID_RESPONSE", status, "The supplier's answer is not OCTO JSON.", exception);
            }

            if (body is null)
            {
                throw new SupplierCallException(SupplierFailure.Refused, "INVALID_RESPONSE", status, "The supplier's answer is empty.");
            }

            var next = response.Headers.TryGetValues("Octo-Next-Page", out var values) ? values.FirstOrDefault() : null;
            return (body, next);
        }
    }

    /// <summary>
    /// The cursor of the next page, exactly as <c>Octo-Next-Page</c> gave it, URL-encoded. Ventrata's pagination page names the parameter <c>page</c>; the OCTO supplier this client is tested against
    /// reads <c>cursor</c>. Both carry the same opaque value, so either kind of supplier reads the page it asked for (NOTES.md).
    /// </summary>
    internal static string CursorQuery(string cursor)
    {
        var value = Uri.EscapeDataString(cursor);
        return "&page=" + value + "&cursor=" + value;
    }

    /// <summary>The headers OCTO wants on every request: the capabilities (required, also when empty) and, in test mode, <c>Octo-Env: test</c>.</summary>
    internal static void AddHeaders(HttpRequestMessage request, SupplierConnection connection)
    {
        request.Headers.TryAddWithoutValidation("Octo-Capabilities", connection.Capabilities);
        if (connection.TestMode)
        {
            request.Headers.TryAddWithoutValidation("Octo-Env", "test");
        }
    }

    // Everything but the caller's own cancellation is a failure of the call; the caller's cancellation goes up as it is.
    private static SupplierCallException? Classify(Exception exception, CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        return exception switch
        {
            OutgoingCredentialMissingException missing => new SupplierCallException(SupplierFailure.NotConfigured, "NOT_CONFIGURED", null, "The setting " + missing.Setting + " has no value.", exception),
            OutgoingAddressRefusedException => new SupplierCallException(SupplierFailure.NotConfigured, "ADDRESS_REFUSED", null, "The supplier's address is not allowed.", exception),
            _ => new SupplierCallException(SupplierFailure.NoAnswer, "NO_ANSWER", null, "The supplier did not answer (" + exception.GetType().Name + ").", exception),
        };
    }

    // An OCTO error body: { "error", "errorMessage", "errorCode"? }. Anything else keeps the HTTP status as the code.
    internal static SupplierCallException Refusal(int status, string text)
    {
        string code = "HTTP_" + status;
        string message = "The supplier answered " + status + ".";
        try
        {
            var error = JsonSerializer.Deserialize<ErrorDto>(text, Json);
            if (!string.IsNullOrWhiteSpace(error?.Error))
            {
                code = string.IsNullOrWhiteSpace(error.ErrorCode) ? error.Error : error.Error + "/" + error.ErrorCode;
                message = string.IsNullOrWhiteSpace(error.ErrorMessage) ? message : error.ErrorMessage;
            }
        }
        catch (JsonException)
        {
            // Not an OCTO error body: the status is all we know.
        }

        return new SupplierCallException(SupplierFailure.Refused, Cut(code, 100), status, Cut(message, 500));
    }

    private static string Cut(string text, int length) => text.Length <= length ? text : text[..length];

    private static SupplierProduct Map(ProductDto product) => new(
        product.Id ?? throw new SupplierCallException(SupplierFailure.Refused, "INVALID_RESPONSE", 200, "A product without an id."),
        product.InternalName,
        product.TimeZone,
        product.DefaultCurrency,
        product.AvailabilityType,
        [.. (product.Options ?? []).Select(static o => new SupplierOption(
            o.Id ?? throw new SupplierCallException(SupplierFailure.Refused, "INVALID_RESPONSE", 200, "An option without an id."),
            o.InternalName,
            o.Default ?? false,
            [.. (o.Units ?? []).Select(static u => new SupplierUnit(
                u.Id ?? throw new SupplierCallException(SupplierFailure.Refused, "INVALID_RESPONSE", 200, "A unit without an id."),
                u.InternalName,
                u.Type,
                u.Reference))]))]);

    private static SupplierAvailability Map(AvailabilityDto item)
    {
        if (string.IsNullOrEmpty(item.Id) || string.IsNullOrEmpty(item.LocalDateTimeStart) || string.IsNullOrEmpty(item.Status))
        {
            throw new SupplierCallException(SupplierFailure.Refused, "INVALID_RESPONSE", 200, "An availability without an id, a start or a status.");
        }

        return new SupplierAvailability(item.Id, item.LocalDateTimeStart, item.LocalDateTimeEnd, item.AllDay, item.Available, item.Status, item.Vacancies, item.Capacity);
    }

    private sealed record AvailabilityQueryDto(string ProductId, string OptionId, string LocalDateStart, string LocalDateEnd);

    private sealed record AvailabilityDto(string? Id, string? LocalDateTimeStart, string? LocalDateTimeEnd, bool? AllDay, bool? Available, string? Status, int? Vacancies, int? Capacity);

    private sealed record ReservationDto(Guid Uuid, string ProductId, string OptionId, string AvailabilityId, List<UnitItemDto> UnitItems, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ResellerReference);

    private sealed record UnitItemDto(string UnitId);

    private sealed record ConfirmDto([property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ResellerReference, ContactDto Contact);

    private sealed record ContactDto(string FullName, string EmailAddress);

    private sealed record CancelDto([property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Reason);

    private sealed record ExtendDto;

    private sealed record BookingDto(string? Uuid, string? Status, string? SupplierReference, DateTimeOffset? UtcExpiresAt);

    private sealed record ErrorDto(string? Error, string? ErrorMessage, string? ErrorCode);

    private sealed record ProductDto(string? Id, string? InternalName, string? TimeZone, string? DefaultCurrency, string? AvailabilityType, List<OptionDto>? Options);

    private sealed record OptionDto(string? Id, string? InternalName, [property: JsonPropertyName("default")] bool? Default, List<UnitDto>? Units);

    private sealed record UnitDto(string? Id, string? InternalName, string? Type, string? Reference);
}
