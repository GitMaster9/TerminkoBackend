using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TerminkoBackend.Domain;
using TerminkoBackend.Features.Sessions;
using TerminkoBackend.Infrastructure.Auth;
using TerminkoBackend.Infrastructure.Persistence;
using static TerminkoBackend.Features.Sessions.SessionMapping;

namespace TerminkoBackend.Features.Users;

[ApiController]
[Authorize]
[Route("me")]
public class MeController(AppDbContext db, ICurrentUser currentUser, TimeProvider timeProvider) : ControllerBase
{
    /// <summary>Who am I? Useful to check that authentication works.</summary>
    [HttpGet]
    public async Task<ActionResult<MeResponse>> Get(CancellationToken cancellationToken)
    {
        User user = await db.Users.SingleAsync(u => u.Id == currentUser.Id, cancellationToken);
        return new MeResponse(user.Id, user.Email, user.DisplayName);
    }

    /// <summary>
    /// My upcoming sessions across all my groups, soonest first: the ones I'm signed up for
    /// (confirmed or waiting, cancelled ones included so I see that a game is off).
    /// With includeOpen=true, also open sessions in my groups I haven't signed up for yet.
    /// </summary>
    [HttpGet("sessions")]
    public async Task<ActionResult<IReadOnlyList<MySessionResponse>>> GetMySessions(
        [FromQuery] bool includeOpen,
        CancellationToken cancellationToken)
    {
        Guid me = currentUser.Id;
        DateTime utcNow = timeProvider.GetUtcNow().UtcDateTime;
        // A session that started up to MaxDuration ago may still be running; the exact check is below.
        DateTime earliestStart = utcNow - Session.MaxDuration;

        IQueryable<Guid> myGroupIds = db.GroupMembers
            .Where(m => m.UserId == me)
            .Select(m => m.GroupId);

        List<Session> sessions = await db.Sessions
            .AsNoTracking()
            .Include(s => s.Registrations)
            .Where(s => myGroupIds.Contains(s.GroupId)
                        && s.StartsAtUtc > earliestStart
                        && (s.Registrations.Any(r => r.UserId == me && r.Status == RegistrationStatus.Active)
                            || (includeOpen && s.Status == SessionStatus.Scheduled && s.StartsAtUtc > utcNow)))
            .OrderBy(s => s.StartsAtUtc)
            .ToListAsync(cancellationToken);

        sessions = sessions.Where(s => s.EndsAtUtc > utcNow).ToList();
        if (sessions.Count == 0)
        {
            return new List<MySessionResponse>();
        }

        List<Guid> groupIds = sessions.Select(s => s.GroupId).Distinct().ToList();
        Dictionary<Guid, GroupInfo> groups = await db.Groups
            .Where(g => groupIds.Contains(g.Id))
            .Select(g => new GroupInfo(g.Id, g.Name, g.TimeZoneId))
            .ToDictionaryAsync(g => g.Id, cancellationToken);

        return sessions
            .Select(s =>
            {
                GroupInfo group = groups[s.GroupId];
                TimeZoneInfo timeZone = TimeZoneInfo.FindSystemTimeZoneById(group.TimeZoneId);
                (int confirmed, int waiting) = CountLineUp(s);

                return new MySessionResponse(
                    s.Id,
                    s.GroupId,
                    group.Name,
                    ToGroupTime(s.StartsAtUtc, timeZone),
                    ToGroupTime(s.EndsAtUtc, timeZone),
                    s.Location,
                    s.Status,
                    s.IsOpen(utcNow),
                    s.Capacity,
                    confirmed,
                    waiting,
                    GetMyParticipation(s, me));
            })
            .ToList();
    }

    private sealed record GroupInfo(Guid Id, string Name, string TimeZoneId);
}

public record MeResponse(Guid Id, string Email, string DisplayName);

public record MySessionResponse(
    Guid SessionId,
    Guid GroupId,
    string GroupName,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string Location,
    SessionStatus Status,
    bool IsOpen,
    int Capacity,
    int ConfirmedCount,
    int WaitlistCount,
    MyParticipationResponse Me);
