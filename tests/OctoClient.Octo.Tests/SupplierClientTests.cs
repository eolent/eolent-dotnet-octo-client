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
}
