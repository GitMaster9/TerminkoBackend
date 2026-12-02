using System.Security.Claims;

namespace TerminkoBackend.Infrastructure.Auth;

public class HttpCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public Guid Id => Guid.Parse(GetClaim(ClaimTypes.NameIdentifier));

    public string Email => GetClaim(ClaimTypes.Email);

    private string GetClaim(string type)
    {
        ClaimsPrincipal? principal = httpContextAccessor.HttpContext?.User;

        // Only reachable on endpoints without [Authorize]: a programming error, not a client error.
        return principal?.FindFirstValue(type)
               ?? throw new InvalidOperationException("No authenticated user. Is the endpoint missing [Authorize]?");
    }
}
