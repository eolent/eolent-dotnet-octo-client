using System;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Eolent.Kernel.AspNetCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace OctoClient.Host.Tests;

/// <summary>The application's login (OC5: the web project signs in with the host's own tokens; in development the operator of dev/token.sh signs in with the password dev/up.sh sets).</summary>
public sealed class OwnLoginTests
{
    private static readonly Guid Operator = Guid.Parse("0d0c7c4e-5d2b-4c38-9a51-2f1e3b6a7d01");

    [Fact]
    public void A_hash_verifies_its_password_and_no_other()
    {
        var hash = OwnPasswords.Hash("correct horse");
        Assert.StartsWith("pbkdf2-sha256$", hash, StringComparison.Ordinal);
        Assert.DoesNotContain("correct horse", hash, StringComparison.Ordinal);
        Assert.True(OwnPasswords.Verify("correct horse", hash));
        Assert.False(OwnPasswords.Verify("correct horsf", hash));
        Assert.NotEqual(hash, OwnPasswords.Hash("correct horse"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("plain-text-password")]
    [InlineData("pbkdf2-sha256$1$AAAA$AAAA")]
    [InlineData("pbkdf2-sha256$210000$not base64$AAAA")]
    public void A_hash_not_in_the_format_verifies_nothing(string encoded) => Assert.False(OwnPasswords.Verify("plain-text-password", encoded));

    [Fact]
    public async Task The_right_password_gets_a_token_of_the_account()
    {
        await using var app = await HostAsync();
        using var client = app.GetTestClient();
        using var response = await client.PostAsJsonAsync("/api/v1/login", new { email = "Admin@OctoClient.test", password = "s3cret-pass" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal($"token-for-{Operator}", body.RootElement.GetProperty("token").GetString());
        Assert.Equal("admin@octoclient.test", body.RootElement.GetProperty("email").GetString());
        Assert.Equal("Development operator", body.RootElement.GetProperty("name").GetString());
    }

    [Theory]
    [InlineData("admin@octoclient.test", "wrong")]
    [InlineData("admin@octoclient.test", "")]
    [InlineData("nobody@octoclient.test", "s3cret-pass")]
    [InlineData("", "s3cret-pass")]
    public async Task Anything_else_is_401_without_saying_what_was_wrong(string email, string password)
    {
        await using var app = await HostAsync();
        using var client = app.GetTestClient();
        using var response = await client.PostAsJsonAsync("/api/v1/login", new { email, password });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        Assert.Contains("The e-mail address or the password is not right.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("token", text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_hash_command_is_recognised_only_with_its_flag()
    {
        Assert.False(OwnLogin.TryRunHashCommand(["--migrate"], out _));
    }

    private static async Task<WebApplication> HostAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<IOwnTokenIssuer, FakeIssuer>();
        builder.Services.Configure<OwnGrantOptions>(options => options.Logins.Add(new OwnLoginAccount
        {
            Id = Operator,
            Email = "admin@octoclient.test",
            Name = "Development operator",
            PasswordHash = OwnPasswords.Hash("s3cret-pass"),
        }));
        var app = builder.Build();
        app.MapOwnLogin();
        await app.StartAsync();
        return app;
    }

    private sealed class FakeIssuer : IOwnTokenIssuer
    {
        public string Issue(Guid principalId, Guid? tenantId, TimeSpan? lifetime = null) => $"token-for-{principalId}";
    }
}
