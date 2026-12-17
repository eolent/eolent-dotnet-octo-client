using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using OctoClient.Octo.Application;
using OctoClient.Octo.Infrastructure;

namespace OctoClient.Octo.Tests;

/// <summary>
/// The client of the supplier against recorded answers in OCTO's shapes (docs/integrations.md). The resilience pipeline is tested in Eolent.Kernel.Http, so these tests call the client on a plain
/// HttpClient; the key is never part of them (the kernel adds it).
/// </summary>
public sealed class SupplierClientTests
{
    private sealed class Recorded(params (HttpStatusCode Status, string Body, string? Next)[] answers) : HttpMessageHandler
    {
        private int _next;

        public ConcurrentQueue<(HttpRequestMessage Request, string? Body)> Requests { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Enqueue((request, body));
            var (status, answer, next) = answers[Math.Min(Interlocked.Increment(ref _next) - 1, answers.Length - 1)];
            var response = new HttpResponseMessage(status) { Content = new StringContent(answer) };
            if (next is not null)
            {
                response.Headers.Add("Octo-Next-Page", next);
            }

            return response;
        }
    }

    private static (SupplierClient Client, Recorded Stub, HttpClient Http) Create(params (HttpStatusCode, string, string?)[] answers)
    {
        var stub = new Recorded(answers);
        var http = new HttpClient(stub) { BaseAddress = new Uri("https://api.example.test/octo/") };
        return (new SupplierClient(http), stub, http);
    }

    private const string Products = """
        [{ "id": "e7cc8bb4", "internalName": "Tour", "timeZone": "Europe/Prague", "defaultCurrency": "EUR",
           "options": [{ "id": "DEFAULT", "internalName": "Default", "default": true, "units": [{ "id": "adult", "internalName": "Adult", "type": "ADULT" }, { "id": 7, "type": "CHILD" }] }] }]
        """;

    [Fact]
    public async Task A_page_of_products_is_read_with_its_cursor_and_ids_stay_text()
    {
        var (client, stub, http) = Create((HttpStatusCode.OK, Products, "cursor+1"));
        using (http)
        {
            var page = await client.GetProductsAsync("abc/=", CancellationToken.None);

            Assert.Equal("cursor+1", page.NextCursor);
            var product = Assert.Single(page.Items);
            Assert.Equal(("e7cc8bb4", "Tour", "Europe/Prague", "EUR"), (product.Id, product.Name, product.TimeZone, product.DefaultCurrency));
            var option = Assert.Single(product.Options);
            Assert.Equal(["adult", "7"], option.Units.Select(static u => u.Id));
            Assert.Equal("https://api.example.test/octo/products?limit=100&page=abc%2F%3D", Assert.Single(stub.Requests).Request.RequestUri!.ToString());
        }
    }

    [Fact]
    public async Task The_last_page_has_no_cursor()
    {
        var (client, _, http) = Create((HttpStatusCode.OK, "[]", null));
        using (http)
        {
            Assert.Null((await client.GetProductsAsync(null, CancellationToken.None)).NextCursor);
        }
    }

    [Fact]
    public async Task Availability_is_asked_for_the_window_and_a_missing_vacancy_stays_missing()
    {
        var (client, stub, http) = Create((HttpStatusCode.OK, """[{ "id": "2026-12-20T09:00:00+01:00", "localDateTimeStart": "2026-12-20T09:00:00+01:00", "status": "SOLD_OUT", "available": false }]""", null));
        using (http)
        {
            var slots = await client.GetAvailabilityAsync("p", "o", new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 21), CancellationToken.None);

            var slot = Assert.Single(slots);
            Assert.Null(slot.Vacancies);
            Assert.Equal("SOLD_OUT", slot.Status);
            var body = JsonNode.Parse(Assert.Single(stub.Requests).Body!)!;
            Assert.Equal("2026-12-20", (string?)body["localDateStart"]);
            Assert.Equal("2026-12-21", (string?)body["localDateEnd"]);
        }
    }

    [Fact]
    public async Task A_reservation_posts_the_uuid_and_the_unit_items()
    {
        var (client, stub, http) = Create((HttpStatusCode.OK, """{ "uuid": "u-1", "status": "ON_HOLD", "supplierReference": "SUP-1", "utcExpiresAt": "2026-12-20T08:30:00Z" }""", null));
        using (http)
        {
            var booking = await client.CreateBookingAsync(new SupplierBookingRequest("u-1", "p", "o", "a", ["adult", "adult"], "R-1"), CancellationToken.None);

            Assert.Equal(("ON_HOLD", "SUP-1"), (booking.Status, booking.SupplierReference));
            Assert.Equal(new DateTimeOffset(2026, 12, 20, 8, 30, 0, TimeSpan.Zero), booking.UtcExpiresAt);
            var (request, body) = Assert.Single(stub.Requests);
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://api.example.test/octo/bookings", request.RequestUri!.ToString());
            var sent = JsonNode.Parse(body!)!;
            Assert.Equal("u-1", (string?)sent["uuid"]);
            Assert.Equal(2, sent["unitItems"]!.AsArray().Count);
            Assert.Equal("R-1", (string?)sent["resellerReference"]);
        }
    }

    [Fact]
    public async Task Confirm_sends_the_contact()
    {
        var (client, stub, http) = Create((HttpStatusCode.OK, """{ "uuid": "u-1", "status": "CONFIRMED" }""", null));
        using (http)
        {
            await client.ConfirmBookingAsync("u-1", "Jane Doe", "jane@example.test", null, CancellationToken.None);
            var (request, body) = Assert.Single(stub.Requests);
            Assert.EndsWith("/bookings/u-1/confirm", request.RequestUri!.AbsolutePath, StringComparison.Ordinal);
            Assert.Equal("Jane Doe", (string?)JsonNode.Parse(body!)!["contact"]!["fullName"]);
        }
    }

    [Fact]
    public async Task An_OCTO_error_is_a_refusal_with_the_suppliers_code()
    {
        var (client, _, http) = Create((HttpStatusCode.BadRequest, """{ "error": "INVALID_BOOKING_UUID", "errorMessage": "The booking was not found", "uuid": "u-1" }""", null));
        using (http)
        {
            var failure = await Assert.ThrowsAsync<SupplierCallException>(() => client.GetBookingAsync("u-1", CancellationToken.None));
            Assert.Equal((SupplierFailure.Refused, "INVALID_BOOKING_UUID", 400), (failure.Failure, failure.Code, failure.Status));
            Assert.True(failure.IsUnknownBooking);
        }
    }

    [Fact]
    public async Task An_error_that_is_not_JSON_is_a_refusal_named_after_its_status()
    {
        var (client, _, http) = Create((HttpStatusCode.ServiceUnavailable, "<html>down</html>", null));
        using (http)
        {
            var failure = await Assert.ThrowsAsync<SupplierCallException>(() => client.GetProductsAsync(null, CancellationToken.None));
            Assert.Equal((SupplierFailure.Refused, "HTTP_503"), (failure.Failure, failure.Code));
        }
    }

    [Fact]
    public async Task An_answer_that_cannot_be_read_is_taken_as_no_answer()
    {
        var (client, _, http) = Create((HttpStatusCode.OK, "not json", null));
        using (http)
        {
            var failure = await Assert.ThrowsAsync<SupplierCallException>(() => client.CreateBookingAsync(new SupplierBookingRequest("u", "p", "o", "a", [], null), CancellationToken.None));
            Assert.Equal(SupplierFailure.NoAnswer, failure.Failure);
        }
    }
}
