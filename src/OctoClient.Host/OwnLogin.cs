using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Eolent.Kernel.AspNetCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace OctoClient.Host;

/// <summary>An account that may sign in with a password (configuration <c>Accounts:Logins</c>).</summary>
public sealed class OwnLoginAccount
{
    /// <summary>The account's id: the token's <c>sub</c>. List it under <c>Accounts:Administrators</c> too to make it an administrator.</summary>
    public Guid Id { get; set; }

    /// <summary>The e-mail address the person signs in with (compared without regard to case).</summary>
    public string Email { get; set; } = "";

    /// <summary>The person's name, shown by the web project.</summary>
    public string? Name { get; set; }

    /// <summary>The password's hash as <see cref="OwnPasswords.Hash" /> writes it (<c>dotnet run -- --hash-password</c> reads a password on standard input and prints it). Never the password itself.</summary>
    public string PasswordHash { get; set; } = "";
}

/// <summary>The request of <c>POST /api/v1/login</c>.</summary>
/// <param name="Email">The e-mail address.</param>
/// <param name="Password">The password.</param>
public sealed record LoginRequest(string? Email, string? Password);

/// <summary>The answer of a login that succeeded.</summary>
/// <param name="Token">The host's token for the account (8 hours).</param>
/// <param name="Name">The person's name, when the account has one.</param>
/// <param name="Email">The e-mail address of the account.</param>
public sealed record LoginResponse(string Token, string? Name, string Email);

/// <summary>Password hashes: PBKDF2 with SHA-256, a random 16-byte salt, written as <c>pbkdf2-sha256$&lt;iterations&gt;$&lt;salt&gt;$&lt;hash&gt;</c> (Base64).</summary>
public static class OwnPasswords
{
    private const string Scheme = "pbkdf2-sha256";
    private const int Iterations = 210_000;

    /// <summary>The hash of <paramref name="password" /> with a new salt.</summary>
    public static string Hash(string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, Iterations, HashAlgorithmName.SHA256, 32);
        return string.Join('$', Scheme, Iterations.ToString(CultureInfo.InvariantCulture), Convert.ToBase64String(salt), Convert.ToBase64String(hash));
    }

    /// <summary>Whether <paramref name="password" /> matches <paramref name="encoded" />; false for a hash that is not in the format.</summary>
    public static bool Verify(string password, string encoded)
    {
        ArgumentNullException.ThrowIfNull(password);
        var parts = (encoded ?? "").Split('$');
        if (parts.Length != 4 || parts[0] != Scheme || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var iterations) || iterations < 10_000)
        {
            return false;
        }

        try
        {
            var salt = Convert.FromBase64String(parts[2]);
            var expected = Convert.FromBase64String(parts[3]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

/// <summary>
/// The application's login, <c>POST /api/v1/login</c> with <c>{ "email", "password" }</c>, the one the web project's sign-in form calls: it checks the password against the accounts of <c>Accounts:Logins</c> and answers
/// <c>{ "token", "name", "email" }</c> with a token of <see cref="IOwnTokenIssuer" /> for a user of the built-in tenant, or 401 (problem details) for any mismatch, without saying which part was wrong.
/// </summary>
public static class OwnLogin
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(8);

    // Verified when no account matches, so that an unknown e-mail address costs as much time as a wrong password.
    private static readonly string DummyHash = OwnPasswords.Hash(Guid.NewGuid().ToString());

    /// <summary>Maps the login.</summary>
    public static IEndpointRouteBuilder MapOwnLogin(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/v1/login", (LoginRequest? request, IOptionsMonitor<OwnGrantOptions> options, IOwnTokenIssuer issuer) =>
        {
            var account = Find(options.CurrentValue.Logins, request?.Email);
            var password = request?.Password ?? "";
            var matches = OwnPasswords.Verify(password, account?.PasswordHash ?? DummyHash);
            if (account is null || !matches || password.Length == 0)
            {
                return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "The sign-in failed.", detail: "The e-mail address or the password is not right.");
            }

            return Results.Ok(new LoginResponse(issuer.Issue(account.Id, null, Lifetime), account.Name, account.Email));
        }).AllowAnonymous().ExcludeFromDescription();
        return endpoints;
    }

    private static OwnLoginAccount? Find(IEnumerable<OwnLoginAccount> accounts, string? email)
        => string.IsNullOrWhiteSpace(email) ? null : accounts.FirstOrDefault(a => a.Id != Guid.Empty && string.Equals(a.Email, email.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// <c>dotnet run -- --hash-password</c>: reads a password from standard input (one line) and prints its hash for <c>Accounts:Logins:&lt;n&gt;:PasswordHash</c>. It needs no database; <c>dev/up.sh</c> uses it.
    /// </summary>
    public static bool TryRunHashCommand(string[] args, out int exitCode)
    {
        exitCode = 0;
        if (!args.Contains("--hash-password", StringComparer.Ordinal))
        {
            return false;
        }

        var password = Console.In.ReadLine();
        if (string.IsNullOrEmpty(password))
        {
            Console.Error.WriteLine("--hash-password reads the password from standard input; it was empty.");
            exitCode = 1;
            return true;
        }

        Console.WriteLine(OwnPasswords.Hash(password));
        return true;
    }
}
