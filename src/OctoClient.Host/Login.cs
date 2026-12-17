using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Eolent.Kernel.AspNetCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace OctoClient.Host;

/// <summary>One account that may sign in (configuration <c>Accounts:Logins</c>).</summary>
public sealed class LoginAccount
{
    /// <summary>The account's id: the <c>sub</c> of its tokens (list it in <c>Accounts:Administrators</c> to give it every permission).</summary>
    public Guid Id { get; set; }

    /// <summary>The e-mail it signs in with.</summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>The name the web project shows.</summary>
    public string? Name { get; set; }

    /// <summary>The password's hash: <c>pbkdf2-sha256$&lt;iterations&gt;$&lt;salt base64&gt;$&lt;hash base64&gt;</c>.</summary>
    public string? PasswordHash { get; set; }

    /// <summary>A plain password, read in Development only (the dev scripts set it from <c>.dev/admin-password</c>); a deployment gives a hash.</summary>
    public string? Password { get; set; }
}

/// <summary>
/// The login of the web project (<c>POST /api/v1/login</c> with <c>{ "email", "password" }</c>, answering <c>{ "token", "name", "email" }</c>): the host's own accounts from the configuration,
/// since this application has no identity module and no accounts table. A wrong e-mail or password is the same 401.
/// </summary>
public static class Login
{
    private sealed record Request(string? Email, string? Password);

    /// <summary>Maps the login.</summary>
    public static IEndpointRouteBuilder MapLogin(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        endpoints.MapPost("/api/v1/login", (Func<HttpContext, Task<IResult>>)RunAsync).AllowAnonymous().ExcludeFromDescription();
        return endpoints;
    }

    private static async Task<IResult> RunAsync(HttpContext context)
    {
        Request? request;
        try
        {
            request = await context.Request.ReadFromJsonAsync<Request>(new JsonSerializerOptions(JsonSerializerDefaults.Web), context.RequestAborted).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            request = null;
        }

        var services = context.RequestServices;
        var development = services.GetRequiredService<IHostEnvironment>().IsDevelopment();
        var accounts = services.GetRequiredService<IConfiguration>().GetSection("Accounts:Logins").Get<LoginAccount[]>() ?? [];
        var account = request is { Email: { Length: > 0 } email, Password: { Length: > 0 } password }
            ? accounts.FirstOrDefault(a => string.Equals(a.Email, email, StringComparison.OrdinalIgnoreCase) && Verify(a, password, development))
            : null;
        if (account is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "The e-mail or the password is not right.");
        }

        var token = services.GetRequiredService<IOwnTokenIssuer>().Issue(account.Id, null, null);
        return Results.Ok(new { token, name = account.Name ?? account.Email, email = account.Email });
    }

    /// <summary>Whether <paramref name="password"/> is the account's password.</summary>
    public static bool Verify(LoginAccount account, string password, bool development)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(password);
        if (account.PasswordHash is { Length: > 0 } stored)
        {
            var parts = stored.Split('$');
            if (parts.Length != 4 || parts[0] != "pbkdf2-sha256" || !int.TryParse(parts[1], System.Globalization.CultureInfo.InvariantCulture, out var iterations) || iterations <= 0)
            {
                return false;
            }

            // A malformed stored hash is a failed sign-in (401), not a 500 on every attempt.
            byte[] salt, expected;
            try
            {
                salt = Convert.FromBase64String(parts[2]);
                expected = Convert.FromBase64String(parts[3]);
            }
            catch (FormatException)
            {
                return false;
            }

            if (salt.Length == 0 || expected.Length == 0)
            {
                return false;
            }

            var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }

        return development && account.Password is { Length: > 0 } plain
            && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(plain), Encoding.UTF8.GetBytes(password));
    }
}
