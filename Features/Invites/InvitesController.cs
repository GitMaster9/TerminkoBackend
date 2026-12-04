using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TerminkoBackend.Domain;
using TerminkoBackend.Infrastructure.Auth;
using TerminkoBackend.Infrastructure.Persistence;

namespace TerminkoBackend.Features.Invites;

/// <summary>
/// Looking at an invite before joining. Any signed-in user can call it; joining itself
/// is POST /groups/join.
/// </summary>
[ApiController]
[Authorize]
[Route("invites")]
public class InvitesController(AppDbContext db, ICurrentUser currentUser) : ControllerBase
{
    /// <summary>Preview of the group behind an invite code. 404 if the code is wrong.</summary>
    [HttpGet("{code}")]
    public async Task<ActionResult<InvitePreviewResponse>> Preview(string code, CancellationToken cancellationToken)
    {
        string inviteCode = code.Trim().ToUpperInvariant();
        Guid me = currentUser.Id;

        InviteRow? group = await db.Groups
            .Where(g => g.InviteCode == inviteCode)
            .Select(g => new InviteRow(
                g.Id,
                g.Name,
                g.Members.Count,
                g.Members.Any(m => m.UserId == me)))
            .SingleOrDefaultAsync(cancellationToken);

        if (group is null)
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Invalid invite code.");
        }

        List<Schedule> schedules = await db.Schedules
            .AsNoTracking()
            .Where(s => s.GroupId == group.Id && s.IsActive)
            .ToListAsync(cancellationToken);

        List<InviteScheduleResponse> scheduleResponses = schedules
            .OrderBy(s => ((int)s.DayOfWeek + 6) % 7) // Monday first
            .ThenBy(s => s.StartTime)
            .Select(s => new InviteScheduleResponse(s.DayOfWeek, s.StartTime, s.Location))
            .ToList();

        return new InvitePreviewResponse(group.Name, group.MemberCount, scheduleResponses, group.AlreadyMember);
    }

    private sealed record InviteRow(Guid Id, string Name, int MemberCount, bool AlreadyMember);
}
