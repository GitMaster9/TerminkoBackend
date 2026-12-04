using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using TerminkoBackend.Domain;
using TerminkoBackend.Infrastructure.Persistence;

namespace TerminkoBackend.Infrastructure.Auth;

/// <summary>
/// DEMO ONLY: the caller says who they are with an "X-User-Email" header, no password.
/// Anyone can act as anyone. Replace this handler with real authentication
/// (e.g. JWT) before the app is used by real people; nothing else needs to change.
/// A user is created automatically the first time an email is seen.
/// </summary>
public class EmailHeaderAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory loggerFactory,
    UrlEncoder encoder,
    AppDbContext db)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, loggerFactory, encoder)
{
    public const string SchemeName = "EmailHeader";
    public const string HeaderName = "X-User-Email";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string? headerValue = Request.Headers[HeaderName].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(headerValue))
        {
            return AuthenticateResult.NoResult(); // -> 401 on endpoints with [Authorize]
        }

        string email = Domain.User.NormalizeEmail(headerValue);
        CancellationToken cancellationToken = Context.RequestAborted;

        User? user = await db.Users.SingleOrDefaultAsync(u => u.Email == email, cancellationToken);
        if (user is null)
        {
            try
            {
                user = new User(DisplayNameFromEmail(email), email);
            }
            catch (ArgumentException ex)
            {
                return AuthenticateResult.Fail(ex.Message);
            }

            db.Users.Add(user);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // Two first requests with the same email at the same time: the other one won.
                db.ChangeTracker.Clear();
                user = await db.Users.SingleAsync(u => u.Email == email, cancellationToken);
            }
        }

        Claim[] claims =
        [
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Name, user.DisplayName)
        ];

        ClaimsPrincipal principal = new(new ClaimsIdentity(claims, Scheme.Name));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
    }

    // "ivan.horvat@mail.com" -> "ivan.horvat". Can be changed later.
    private static string DisplayNameFromEmail(string email)
    {
        string localPart = email.Split('@')[0];
        if (string.IsNullOrWhiteSpace(localPart))
        {
            return "Player";
        }

        return localPart.Length > Domain.User.DisplayNameMaxLength
            ? localPart[..Domain.User.DisplayNameMaxLength]
            : localPart;
    }
}
