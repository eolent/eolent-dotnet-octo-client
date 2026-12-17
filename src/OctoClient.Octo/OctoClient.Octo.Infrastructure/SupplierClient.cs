using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Outgoing;
using OctoClient.Octo.Application;

namespace OctoClient.Octo.Infrastructure;

/// <summary>
/// The client of the OCTO supplier, registered with <c>AddEolentHttpClient</c>: timeouts, retries of safe calls only (<c>GET</c>; <c>POST /bookings</c> and the other posts are never repeated),
/// a circuit breaker and logs without headers come from there (docs/integrations.md). The base address is the setting <c>Octo.Supplier.BaseAddress</c>; the kernel adds the credential, the
/// <c>Octo-Capabilities</c> header and <c>Octo-Env: test</c> while the test mode is on: this code never reads or sends them. Paths are relative (no leading slash): the kernel puts the base address in
/// front of them, so <c>https://api.ventrata.com/octo</c> keeps its <c>/octo</c> (checked against a recorder: <c>GET /octo/products?limit=100</c>).
/// </summary>
public sealed class SupplierClient(HttpClient http) : ISupplierClient
{
    /// <summary>The client's name in logs and metrics.</summary>
    public const string Name = "Octo.Supplier";

    /// <summary>The setting with the base address.</summary>
    public const string BaseAddressSetting = "Octo.Supplier.BaseAddress";

    /// <summary>The secret setting with the API key; the kernel sends it (sent as Authorization: Bearer) to the base address only.</summary>
    public const string ApiKeySetting = "Octo.Supplier.ApiKey";

    /// <summary>The page size of the lists (the most OCTO allows).</summary>
    public const int PageSize = 100;

    /// <inheritdoc />
    public async Task<SupplierPage<SupplierProduct>> GetProductsAsync(string? cursor, CancellationToken cancellationToken)
    {
        var path = $"products?limit={PageSize}" + (string.IsNullOrEmpty(cursor) ? string.Empty : "&page=" + Uri.EscapeDataString(cursor));
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        var (body, next) = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        var items = Read(body, static node => node.AsArray().OfType<JsonObject>().Select(Product).ToList());
        return new SupplierPage<SupplierProduct>(items, string.IsNullOrEmpty(next) ? null : next);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SupplierAvailability>> GetAvailabilityAsync(string productId, string optionId, DateOnly first, DateOnly last, CancellationToken cancellationToken)
    {
        var payload = new JsonObject
        {
            ["productId"] = productId,
            ["optionId"] = optionId,
            ["localDateStart"] = first.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["localDateEnd"] = last.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        };
        using var request = Post("availability", payload);
        var (body, _) = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        return Read(body, static node => node.AsArray().OfType<JsonObject>().Select(Availability).ToList());
    }

    /// <inheritdoc />
    public Task<SupplierBooking> CreateBookingAsync(SupplierBookingRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var units = new JsonArray();
        foreach (var unitId in request.UnitIds)
        {
            units.Add(new JsonObject { ["unitId"] = unitId });
        }

        var payload = new JsonObject
        {
            ["uuid"] = request.Uuid,
            ["productId"] = request.ProductId,
            ["optionId"] = request.OptionId,
            ["availabilityId"] = request.AvailabilityId,
            ["unitItems"] = units,
        };
        if (request.ResellerReference is not null)
        {
            payload["resellerReference"] = request.ResellerReference;
        }

        // A POST: the kernel's pipeline never repeats it (it is not marked SetRetryable), so a lost answer reaches the caller as NoAnswer.
        return BookingAsync(Post("bookings", payload), cancellationToken);
    }

    /// <inheritdoc />
    public Task<SupplierBooking> ConfirmBookingAsync(string uuid, string fullName, string emailAddress, string? resellerReference, CancellationToken cancellationToken)
    {
        var payload = new JsonObject { ["contact"] = new JsonObject { ["fullName"] = fullName, ["emailAddress"] = emailAddress } };
        if (resellerReference is not null)
        {
            payload["resellerReference"] = resellerReference;
        }

        return BookingAsync(Post($"bookings/{Uri.EscapeDataString(uuid)}/confirm", payload), cancellationToken);
    }

    /// <inheritdoc />
    public Task<SupplierBooking> CancelBookingAsync(string uuid, string? reason, CancellationToken cancellationToken)
    {
        var payload = new JsonObject();
        if (reason is not null)
        {
            payload["reason"] = reason;
        }

        return BookingAsync(Post($"bookings/{Uri.EscapeDataString(uuid)}/cancel", payload), cancellationToken);
    }

    /// <inheritdoc />
    public Task<SupplierBooking> ExtendBookingAsync(string uuid, CancellationToken cancellationToken)
        => BookingAsync(Post($"bookings/{Uri.EscapeDataString(uuid)}/extend", new JsonObject()), cancellationToken);

    /// <inheritdoc />
    public Task<SupplierBooking> GetBookingAsync(string uuid, CancellationToken cancellationToken)
        => BookingAsync(new HttpRequestMessage(HttpMethod.Get, $"bookings/{Uri.EscapeDataString(uuid)}"), cancellationToken);

    private async Task<SupplierBooking> BookingAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using (request)
        {
            var (body, _) = await SendAsync(request, cancellationToken).ConfigureAwait(false);
            return Read(body, static node => Booking(node.AsObject()));
        }
    }

    private static HttpRequestMessage Post(string path, JsonObject payload)
        => new(HttpMethod.Post, path) { Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json") };

    // Sends one request and returns the body and the Octo-Next-Page header; every failure becomes a SupplierCallException.
    private async Task<(string Body, string? Next)> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (OutgoingCallException failure)
        {
            throw Map(failure);
        }

        using (response)
        {
            string body;
            try
            {
                body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException lost)
            {
                throw new SupplierCallException(SupplierFailure.NoAnswer, "NO_ANSWER", "The connection to the supplier was lost while its answer was read.", null, lost);
            }

            if (!response.IsSuccessStatusCode)
            {
                throw Refusal((int)response.StatusCode, body);
            }

            var next = response.Headers.TryGetValues("Octo-Next-Page", out var values) ? values.FirstOrDefault() : null;
            return (body, next);
        }
    }

    private static SupplierCallException Map(OutgoingCallException failure) => failure.Kind switch
    {
        OutgoingCallFailureKind.NoAnswer => new SupplierCallException(SupplierFailure.NoAnswer, "NO_ANSWER", "The supplier did not answer (a timeout or a lost connection).", null, failure),
        OutgoingCallFailureKind.CircuitOpen => new SupplierCallException(SupplierFailure.NotSent, "CIRCUIT_OPEN", "Calls to the supplier are paused after repeated failures; nothing was sent.", null, failure),
        OutgoingCallFailureKind.NotConfigured => new SupplierCallException(SupplierFailure.NotSent, "NOT_CONFIGURED", "The supplier connection is not configured (its address or key); nothing was sent.", null, failure),
        _ => Refusal(failure.StatusCode is { } status ? (int)status : 0, failure.ResponseBody),
    };

    // OCTO answers an error with { "error": "<code>", "errorMessage": "..." }; only those two fields are kept, never the rest of the body.
    internal static SupplierCallException Refusal(int status, string? body)
    {
        string? code = null, message = null;
        try
        {
            if (!string.IsNullOrWhiteSpace(body) && JsonNode.Parse(body) is JsonObject error)
            {
                code = Text(error, "error");
                message = Text(error, "errorMessage");
            }
        }
        catch (JsonException)
        {
            // Not JSON: the status says enough.
        }

        return new SupplierCallException(SupplierFailure.Refused, code ?? $"HTTP_{status}", message ?? $"The supplier answered {status}.", status);
    }

    private static T Read<T>(string body, Func<JsonNode, T> read)
    {
        try
        {
            return JsonNode.Parse(body) is { } node ? read(node) : throw new JsonException("The answer is empty.");
        }
        catch (Exception unreadable) when (unreadable is JsonException or InvalidOperationException or FormatException)
        {
            // The supplier answered, but not in OCTO's shape: what it did is not known, as with no answer.
            throw new SupplierCallException(SupplierFailure.NoAnswer, "UNREADABLE_ANSWER", "The supplier's answer could not be read.", null, unreadable);
        }
    }

    private static SupplierProduct Product(JsonObject node)
    {
        var id = Id(node);
        var options = (node["options"] as JsonArray)?.OfType<JsonObject>().Select(Option).ToList() ?? [];
        return new SupplierProduct(id, NameOf(node, id), Text(node, "timeZone"), Text(node, "defaultCurrency"), options);
    }

    private static SupplierOption Option(JsonObject node)
    {
        var id = Id(node);
        var units = (node["units"] as JsonArray)?.OfType<JsonObject>().Select(Unit).ToList() ?? [];
        return new SupplierOption(id, NameOf(node, id), node["default"] is JsonValue value && value.TryGetValue<bool>(out var isDefault) ? isDefault : null, units);
    }

    private static SupplierUnit Unit(JsonObject node)
    {
        var id = Id(node);
        return new SupplierUnit(id, NameOf(node, id), Text(node, "type"));
    }

    private static SupplierAvailability Availability(JsonObject node) => new(
        Id(node),
        Text(node, "localDateTimeStart") ?? throw new FormatException("An availability without localDateTimeStart."),
        Text(node, "localDateTimeEnd"),
        Text(node, "status"),
        Int(node, "vacancies"),
        Int(node, "capacity"),
        node["available"] is JsonValue value && value.TryGetValue<bool>(out var available) ? available : null);

    private static SupplierBooking Booking(JsonObject node)
    {
        DateTimeOffset? expires = Text(node, "utcExpiresAt") is { } text && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? at : null;
        return new SupplierBooking(Text(node, "uuid"), Text(node, "status"), Text(node, "supplierReference"), expires);
    }

    // Identifiers are kept as sent, as text: a number is kept as its digits, never parsed into anything else.
    private static string Id(JsonObject node) => Text(node, "id") ?? throw new FormatException("A record without an id.");

    private static string NameOf(JsonObject node, string id) => Text(node, "internalName") ?? Text(node, "title") ?? Text(node, "reference") ?? id;

    private static string? Text(JsonObject node, string name) => node[name] is JsonValue value
        ? value.GetValueKind() switch
        {
            JsonValueKind.String => value.GetValue<string>(),
            JsonValueKind.Number => value.ToJsonString(),
            _ => null,
        }
        : null;

    private static int? Int(JsonObject node, string name) => node[name] is JsonValue value && value.GetValueKind() == JsonValueKind.Number && value.TryGetValue<int>(out var number) ? number : null;
}
