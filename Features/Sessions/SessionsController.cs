using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TerminkoBackend.Domain;
using TerminkoBackend.Infrastructure.Auth;
using TerminkoBackend.Infrastructure.Persistence;

namespace TerminkoBackend.Features.Sessions;

/// <summary>
/// Sessions of a group: the line-up with the waiting list, signing up and cancelling.
/// Only group members can see or join sessions; admins can cancel a session or change its capacity.
/// </summary>
[ApiController]
[Authorize]
[Route("groups/{groupId:guid}/sessions")]
public class SessionsController(
    AppDbContext db,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    ILogger<SessionsController> logger) : ControllerBase
{
    /// <summary>Sessions that haven't ended yet (including cancelled ones), soonest first.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<SessionSummaryResponse>>> GetUpcoming(Guid groupId, CancellationToken cancellationToken)
    {
        GroupAccess? access = await GetAccessAsync(groupId, cancellationToken);
        if (access is null)
            return GroupNotFound();

        DateTime utcNow = UtcNow();
        // A session that started up to MaxDuration ago may still be running; the exact check is below.
        DateTime earliestStart = utcNow - Session.MaxDuration;

        List<Session> sessions = await db.Sessions
            .AsNoTracking()
            .Include(s => s.Registrations)
            .Where(s => s.GroupId == groupId && s.StartsAtUtc > earliestStart)
            .OrderBy(s => s.StartsAtUtc)
            .ToListAsync(cancellationToken);

        TimeZoneInfo timeZone = access.TimeZone;
        Guid me = currentUser.Id;

        return sessions
            .Where(s => s.EndsAtUtc > utcNow)
            .Select(s =>
            {
                int active = s.Registrations.Count(r => r.IsActive);
                return new SessionSummaryResponse(
                    s.Id,
                    ToGroupTime(s.StartsAtUtc, timeZone),
                    ToGroupTime(s.EndsAtUtc, timeZone),
                    s.Location,
                    s.Capacity,
                    s.Status,
                    s.IsOpen(utcNow),
                    Math.Min(active, s.Capacity),
                    Math.Max(0, active - s.Capacity),
                    GetMyParticipation(s, me));
            })
            .ToList();
    }

    /// <summary>The line-up: confirmed players and the waiting list, in sign-up order.</summary>
    [HttpGet("{sessionId:guid}")]
    public async Task<ActionResult<SessionDetailsResponse>> Get(Guid groupId, Guid sessionId, CancellationToken cancellationToken)
    {
        GroupAccess? access = await GetAccessAsync(groupId, cancellationToken);
        if (access is null)
            return GroupNotFound();

        SessionDetailsResponse? details = await LoadDetailsAsync(groupId, sessionId, access.TimeZone, cancellationToken);
        return details is null ? SessionNotFound() : details;
    }

    /// <summary>
    /// Signs me up. When the session is full I land on the waiting list.
    /// Returns the updated line-up; "me" shows where I ended up.
    /// </summary>
    [HttpPost("{sessionId:guid}/registration")]
    public async Task<ActionResult<SessionDetailsResponse>> SignUp(Guid groupId, Guid sessionId, CancellationToken cancellationToken)
    {
        GroupAccess? access = await GetAccessAsync(groupId, cancellationToken);
        if (access is null)
            return GroupNotFound();

        Session? session = await LoadSessionAsync(groupId, sessionId, cancellationToken);
        if (session is null)
            return SessionNotFound();

        session.Register(currentUser.Id, UtcNow());
        await db.SaveChangesAsync(cancellationToken);

        return (await LoadDetailsAsync(groupId, sessionId, access.TimeZone, cancellationToken))!;
    }

    /// <summary>Cancels my sign-up. If I was confirmed, the first player on the waiting list moves up.</summary>
    [HttpDelete("{sessionId:guid}/registration")]
    public async Task<ActionResult<SessionDetailsResponse>> CancelSignUp(Guid groupId, Guid sessionId, CancellationToken cancellationToken)
    {
        GroupAccess? access = await GetAccessAsync(groupId, cancellationToken);
        if (access is null)
            return GroupNotFound();

        Session? session = await LoadSessionAsync(groupId, sessionId, cancellationToken);
        if (session is null)
            return SessionNotFound();

        Guid? movedUp = session.Unregister(currentUser.Id, UtcNow());
        await db.SaveChangesAsync(cancellationToken);

        if (movedUp is not null)
        {
            // TODO: push notification "You're in!" once notifications exist.
            logger.LogInformation("User {UserId} moved up from the waiting list for session {SessionId}", movedUp, sessionId);
        }

        return (await LoadDetailsAsync(groupId, sessionId, access.TimeZone, cancellationToken))!;
    }

    /// <summary>Admin: cancels the session (e.g. hall unavailable). It won't be recreated by the generator.</summary>
    [HttpPost("{sessionId:guid}/cancel")]
    public async Task<ActionResult<SessionDetailsResponse>> Cancel(Guid groupId, Guid sessionId, CancellationToken cancellationToken)
    {
        GroupAccess? access = await GetAccessAsync(groupId, cancellationToken);
        if (access is null)
            return GroupNotFound();
        if (!access.IsAdmin)
            return AdminOnly();

        Session? session = await LoadSessionAsync(groupId, sessionId, cancellationToken);
        if (session is null)
            return SessionNotFound();

        session.Cancel();
        await db.SaveChangesAsync(cancellationToken);

        return (await LoadDetailsAsync(groupId, sessionId, access.TimeZone, cancellationToken))!;
    }

    /// <summary>Admin: changes the capacity of this one session (the weekly schedule stays the same).</summary>
    [HttpPut("{sessionId:guid}/capacity")]
    public async Task<ActionResult<SessionDetailsResponse>> ChangeCapacity(Guid groupId, Guid sessionId, ChangeCapacityRequest request, CancellationToken cancellationToken)
    {
        GroupAccess? access = await GetAccessAsync(groupId, cancellationToken);
        if (access is null)
            return GroupNotFound();
        if (!access.IsAdmin)
            return AdminOnly();

        Session? session = await LoadSessionAsync(groupId, sessionId, cancellationToken);
        if (session is null)
            return SessionNotFound();

        session.ChangeCapacity(request.Capacity, UtcNow());
        await db.SaveChangesAsync(cancellationToken);

        return (await LoadDetailsAsync(groupId, sessionId, access.TimeZone, cancellationToken))!;
    }

    // ---- Loading ----

    /// <summary>The group's time zone and my role, or null if the group doesn't exist or I'm not a member.</summary>
    private async Task<GroupAccess?> GetAccessAsync(Guid groupId, CancellationToken cancellationToken)
    {
        Guid me = currentUser.Id;

        GroupAccessRow? row = await db.Groups
            .Where(g => g.Id == groupId)
            .Select(g => new GroupAccessRow(
                g.TimeZoneId,
                g.Members.Where(m => m.UserId == me).Select(m => (GroupRole?)m.Role).FirstOrDefault()))
            .SingleOrDefaultAsync(cancellationToken);

        if (row?.MyRole is null)
            return null;

        return new GroupAccess(TimeZoneInfo.FindSystemTimeZoneById(row.TimeZoneId), row.MyRole == GroupRole.Admin);
    }

    /// <summary>Tracked session with all registrations, for changes.</summary>
    private Task<Session?> LoadSessionAsync(Guid groupId, Guid sessionId, CancellationToken cancellationToken) =>
        db.Sessions
            .Include(s => s.Registrations)
            .SingleOrDefaultAsync(s => s.Id == sessionId && s.GroupId == groupId, cancellationToken);

    private async Task<SessionDetailsResponse?> LoadDetailsAsync(Guid groupId, Guid sessionId, TimeZoneInfo timeZone, CancellationToken cancellationToken)
    {
        Session? session = await db.Sessions
            .AsNoTracking()
            .Include(s => s.Registrations)
            .ThenInclude(r => r.User)
            .SingleOrDefaultAsync(s => s.Id == sessionId && s.GroupId == groupId, cancellationToken);

        if (session is null)
            return null;

        List<ParticipantResponse> queue = session.GetActiveRegistrations()
            .Select((r, index) => new ParticipantResponse(index + 1, r.UserId, r.User.DisplayName, r.RegisteredAtUtc))
            .ToList();

        return new SessionDetailsResponse(
            session.Id,
            session.ScheduleId,
            ToGroupTime(session.StartsAtUtc, timeZone),
            ToGroupTime(session.EndsAtUtc, timeZone),
            session.Location,
            session.Capacity,
            session.Status,
            session.IsOpen(UtcNow()),
            GetMyParticipation(session, currentUser.Id),
            queue.Take(session.Capacity).ToList(),
            queue.Skip(session.Capacity).ToList());
    }

    // ---- Mapping ----

    private static MyParticipationResponse GetMyParticipation(Session session, Guid userId)
    {
        int? position = session.GetPosition(userId);

        ParticipationStatus status = position switch
        {
            null => ParticipationStatus.NotSignedUp,
            _ when position <= session.Capacity => ParticipationStatus.Confirmed,
            _ => ParticipationStatus.Waitlisted
        };

        return new MyParticipationResponse(status, position);
    }

    private static DateTimeOffset ToGroupTime(DateTime utc, TimeZoneInfo timeZone) =>
        TimeZoneInfo.ConvertTime(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)), timeZone);

    private DateTime UtcNow() => timeProvider.GetUtcNow().UtcDateTime;

    private ObjectResult GroupNotFound() =>
        Problem(statusCode: StatusCodes.Status404NotFound, title: "Group not found.");

    private ObjectResult SessionNotFound() =>
        Problem(statusCode: StatusCodes.Status404NotFound, title: "Session not found.");

    private ObjectResult AdminOnly() =>
        Problem(statusCode: StatusCodes.Status403Forbidden, title: "Only group admins can do this.");

    private sealed record GroupAccessRow(string TimeZoneId, GroupRole? MyRole);

    private sealed record GroupAccess(TimeZoneInfo TimeZone, bool IsAdmin);
}
