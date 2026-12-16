using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using OctoClient.Octo.Application;
using OctoClient.Octo.Infrastructure;

namespace OctoClient.Octo.Tests;

/// <summary>
/// The client of the supplier against recorded OCTO answers (docs/integrations.md): one test for each answer the module must handle. The resilience pipeline is tested in Eolent.Kernel.Http, so these
/// tests call the client on a plain HttpClient.
/// </summary>
public sealed class SupplierClientTests
{
    private const string PageOne = """
        [{"id":"p1","internalName":"Harbour walk","timeZone":"Europe/Prague","availabilityType":"START_TIME","defaultCurrency":"EUR",
          "options":[{"id":"DEFAULT","default":true,"internalName":"Standard","units":[{"id":"ADULT","internalName":"adult","reference":null,"type":"ADULT"}]}]}]
        """;

    private const string PageTwo = """[{"id":"p2","internalName":"Castle tour","options":[]}]""";

    private sealed class Settings(SupplierConnection connection) : ISupplierSettings
    {
        public Task<SupplierConnection> GetAsync(CancellationToken cancellationToken) => Task.FromResult(connection);
    }

    /// <summary>Answers each request with the next recorded answer and keeps the requests.</summary>
    private sealed class Recorded(params Func<HttpResponseMessage>[] answers) : HttpMessageHandler
    {
        private int _next;

        public ConcurrentQueue<HttpRequestMessage> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Enqueue(request);
            return Task.FromResult(answers[Math.Min(Interlocked.Increment(ref _next) - 1, answers.Length - 1)]());
        }
    }

    private static Func<HttpResponseMessage> Answer(HttpStatusCode status, string body, string? nextPage = null) => () =>
    {
        var response = new HttpResponseMessage(status) { Content = new StringContent(body) };
        if (nextPage is not null)
        {
            response.Headers.Add("Octo-Next-Page", nextPage);
        }

        return response;
    };

    private static SupplierClient Client(HttpMessageHandler handler, bool testMode = true, string capabilities = "octo/pricing")
        => new(new HttpClient(handler) { BaseAddress = new Uri("https://supplier.test/octo/") }, new Settings(new SupplierConnection(capabilities, testMode, 14)));

    [Fact]
    public async Task Products_are_read_from_every_page_following_Octo_Next_Page()
    {
        var stub = new Recorded(Answer(HttpStatusCode.OK, PageOne, "cursor/2+x"), Answer(HttpStatusCode.OK, PageTwo));

        var products = await Client(stub).GetProductsAsync(CancellationToken.None);

        Assert.Equal(["p1", "p2"], products.Select(static p => p.Id));
        var first = products[0];
        Assert.Equal(("Harbour walk", "Europe/Prague", "EUR"), (first.InternalName, first.TimeZone, first.DefaultCurrency));
        var option = Assert.Single(first.Options);
        Assert.True(option.IsDefault);
        Assert.Equal("ADULT", Assert.Single(option.Units).Type);
        var requests = stub.Requests.ToArray();
        Assert.Equal("https://supplier.test/octo/products?limit=100", requests[0].RequestUri!.ToString());
        Assert.Equal("https://supplier.test/octo/products?limit=100&page=cursor%2F2%2Bx&cursor=cursor%2F2%2Bx", requests[1].RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task Every_request_sends_the_capabilities_and_in_test_mode_Octo_Env_test()
    {
        var stub = new Recorded(Answer(HttpStatusCode.OK, "[]"));

        await Client(stub).GetProductsAsync(CancellationToken.None);

        var request = Assert.Single(stub.Requests);
        Assert.Equal("octo/pricing", Assert.Single(request.Headers.GetValues("Octo-Capabilities")));
        Assert.Equal("test", Assert.Single(request.Headers.GetValues("Octo-Env")));
    }

    [Fact]
    public async Task Outside_test_mode_no_Octo_Env_is_sent()
    {
        var stub = new Recorded(Answer(HttpStatusCode.OK, "[]"));

        await Client(stub, testMode: false).GetProductsAsync(CancellationToken.None);

        Assert.False(Assert.Single(stub.Requests).Headers.Contains("Octo-Env"));
    }

    [Fact]
    public async Task An_OCTO_error_is_a_refusal_with_the_suppliers_code()
    {
        var stub = new Recorded(Answer(HttpStatusCode.Forbidden, """{"error":"FORBIDDEN","errorCode":"CONNECTION_NOT_FOUND","errorMessage":"No connection."}"""));

        var failure = await Assert.ThrowsAsync<SupplierCallException>(() => Client(stub).GetProductsAsync(CancellationToken.None));

        Assert.Equal((SupplierFailure.Refused, "FORBIDDEN/CONNECTION_NOT_FOUND", (int?)403), (failure.Failure, failure.SupplierError, failure.Status));
    }

    [Fact]
    public async Task A_server_error_without_an_OCTO_body_is_a_refusal_with_its_status()
    {
        var stub = new Recorded(Answer(HttpStatusCode.BadGateway, "<html>bad gateway</html>"));

        var failure = await Assert.ThrowsAsync<SupplierCallException>(() => Client(stub).GetProductsAsync(CancellationToken.None));

        Assert.Equal((SupplierFailure.Refused, "HTTP_502"), (failure.Failure, failure.SupplierError));
    }

    [Fact]
    public async Task A_body_that_is_not_OCTO_is_a_refusal()
    {
        var stub = new Recorded(Answer(HttpStatusCode.OK, "{not json"));

        var failure = await Assert.ThrowsAsync<SupplierCallException>(() => Client(stub).GetProductsAsync(CancellationToken.None));

        Assert.Equal((SupplierFailure.Refused, "INVALID_RESPONSE"), (failure.Failure, failure.SupplierError));
    }

    [Fact]
    public async Task A_dropped_connection_or_a_timeout_is_no_answer()
    {
        var dropped = new Recorded(() => throw new HttpRequestException("connection reset"));
        var timedOut = new Recorded(() => throw new TaskCanceledException("timeout"));

        var first = await Assert.ThrowsAsync<SupplierCallException>(() => Client(dropped).GetProductsAsync(CancellationToken.None));
        var second = await Assert.ThrowsAsync<SupplierCallException>(() => Client(timedOut).GetProductsAsync(CancellationToken.None));

        Assert.Equal(SupplierFailure.NoAnswer, first.Failure);
        Assert.Equal(SupplierFailure.NoAnswer, second.Failure);
    }

    /// <summary>Keeps the body of each request before the client disposes it.</summary>
    private sealed class BodyRecorder(Func<HttpResponseMessage> answer) : HttpMessageHandler
    {
        public ConcurrentQueue<(HttpMethod Method, string Uri, string Body)> Requests { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Enqueue((request.Method, request.RequestUri!.AbsoluteUri, body));
            return answer();
        }
    }

    private const string Availability = """
        [{"id":"2026-12-16T17:00:00+09:00","localDateTimeStart":"2026-12-16T17:00:00+09:00","localDateTimeEnd":"2026-12-16T19:00:00+09:00","allDay":false,"available":true,"status":"AVAILABLE","vacancies":10,"capacity":10,"openingHours":[]},
         {"id":"2026-12-16T19:00:00+09:00","localDateTimeStart":"2026-12-16T19:00:00+09:00","localDateTimeEnd":"2026-12-16T21:00:00+09:00","allDay":false,"available":true,"status":"FREESALE","vacancies":null,"capacity":null,"openingHours":[]}]
        """;

    [Fact]
    public async Task Availability_is_asked_for_the_suppliers_product_and_option_and_the_local_dates()
    {
        var stub = new BodyRecorder(Answer(HttpStatusCode.OK, Availability));

        var slots = await Client(stub).GetAvailabilityAsync("p2", "EVENING", new DateOnly(2026, 12, 16), new DateOnly(2026, 12, 18), CancellationToken.None);

        var (method, uri, body) = Assert.Single(stub.Requests);
        Assert.Equal(HttpMethod.Post, method);
        Assert.Equal("https://supplier.test/octo/availability", uri);
        Assert.Contains("\"productId\":\"p2\"", body, StringComparison.Ordinal);
        Assert.Contains("\"optionId\":\"EVENING\"", body, StringComparison.Ordinal);
        Assert.Contains("\"localDateStart\":\"2026-12-16\"", body, StringComparison.Ordinal);
        Assert.Contains("\"localDateEnd\":\"2026-12-18\"", body, StringComparison.Ordinal);
        Assert.Equal(["2026-12-16T17:00:00+09:00", "2026-12-16T19:00:00+09:00"], slots.Select(static s => s.Id));
        Assert.Equal((10, "AVAILABLE"), (slots[0].Vacancies, slots[0].Status));
    }

    [Fact]
    public async Task A_FREESALE_availability_keeps_no_vacancies()
    {
        var slots = await Client(new BodyRecorder(Answer(HttpStatusCode.OK, Availability))).GetAvailabilityAsync("p2", "EVENING", new DateOnly(2026, 12, 16), new DateOnly(2026, 12, 16), CancellationToken.None);

        Assert.Equal(("FREESALE", null, null), (slots[1].Status, slots[1].Vacancies, slots[1].Capacity));
    }

    [Fact]
    public async Task An_availability_error_is_a_refusal_with_the_suppliers_code()
    {
        var stub = new BodyRecorder(Answer(HttpStatusCode.BadRequest, """{"error":"INVALID_OPTION_ID","errorMessage":"Unknown product or option."}"""));

        var failure = await Assert.ThrowsAsync<SupplierCallException>(() => Client(stub).GetAvailabilityAsync("p2", "NOPE", new DateOnly(2026, 12, 16), new DateOnly(2026, 12, 16), CancellationToken.None));

        Assert.Equal((SupplierFailure.Refused, "INVALID_OPTION_ID", 400), (failure.Failure, failure.SupplierError, failure.Status));
    }

    [Fact]
    public async Task An_availability_without_an_id_is_a_refusal()
    {
        var stub = new BodyRecorder(Answer(HttpStatusCode.OK, """[{"localDateTimeStart":"2026-12-16T17:00:00+09:00","status":"AVAILABLE"}]"""));

        var failure = await Assert.ThrowsAsync<SupplierCallException>(() => Client(stub).GetAvailabilityAsync("p2", "EVENING", new DateOnly(2026, 12, 16), new DateOnly(2026, 12, 16), CancellationToken.None));

        Assert.Equal("INVALID_RESPONSE", failure.SupplierError);
    }
}
