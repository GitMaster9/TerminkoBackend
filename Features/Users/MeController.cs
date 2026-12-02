using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TerminkoBackend.Domain;
using TerminkoBackend.Infrastructure.Auth;
using TerminkoBackend.Infrastructure.Persistence;

namespace TerminkoBackend.Features.Users;

[ApiController]
[Authorize]
[Route("me")]
public class MeController(AppDbContext db, ICurrentUser currentUser) : ControllerBase
{
    /// <summary>Who am I? Useful to check that authentication works.</summary>
    [HttpGet]
    public async Task<ActionResult<MeResponse>> Get(CancellationToken cancellationToken)
    {
        User user = await db.Users.SingleAsync(u => u.Id == currentUser.Id, cancellationToken);
        return new MeResponse(user.Id, user.Email, user.DisplayName);
    }
}

public record MeResponse(Guid Id, string Email, string DisplayName);
