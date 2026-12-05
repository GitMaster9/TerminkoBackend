using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TerminkoBackend.Domain;
using TerminkoBackend.Infrastructure.Auth;
using TerminkoBackend.Infrastructure.Persistence;
using static TerminkoBackend.Features.Sessions.SessionMapping;

namespace TerminkoBackend.Features.Sessions;

/// <summary>
/// Sessions of a group: the line-up with the waiting list, signing up and cancelling.
/// Sessions exist only once an admin opens them (from a weekly schedule or as a one-off);
/// nothing is created automatically. Admins can also cancel a session or change its capacity.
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
        {
            return GroupNotFound();
        }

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
        {
            return GroupNotFound();
        }

        SessionDetailsResponse? details = await LoadDetailsAsync(groupId, sessionId, access.TimeZone, cancellationToken);
        return details is null ? SessionNotFound() : details;
    }

    /// <summary>
    /// Admin: opens the session of a weekly schedule, so members can sign up.
    /// Without a date it opens the next week that isn't open yet (so pressing
    /// "open next" twice opens this week, then next week).
    /// </summary>
    [HttpPost("from-schedule")]
    public async Task<ActionResult<SessionDetailsResponse>> OpenFromSchedule(Guid groupId, OpenFromScheduleRequest request, CancellationToken cancellationToken)
    {
        GroupAccess? access = await GetAccessAsync(groupId, cancellationToken);
        if (access is null)
        {
            return GroupNotFound();
        }

        if (!access.IsAdmin)
        {
            return AdminOnly();
        }

        Schedule? schedule = await db.Schedules
            .AsNoTracking()
            .SingleOrDefaultAsync(s => s.Id == request.ScheduleId && s.GroupId == groupId, cancellationToken);
        if (schedule is null)
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Schedule not found.");
        }

        DateOnly date;
        if (request.Date is DateOnly requestedDate)
        {
            date = requestedDate;
            if (await ScheduleHasSessionOnAsync(schedule.Id, date, access.TimeZone, cancellationToken))
            {
                return Problem(statusCode: StatusCodes.Status409Conflict, title: "That day's session is already open (or was cancelled).");
            }
        }
        else
        {
            // Skip weeks that are already open, even if their time was moved (e.g. 20:00 -> 20:30).
            date = schedule.GetNextDate(UtcNow(), access.TimeZone);
            for (int week = 0; week < 52 && await ScheduleHasSessionOnAsync(schedule.Id, date, access.TimeZone, cancellationToken); week++)
            {
                date = date.AddDays(7);
            }
        }

        Session session = schedule.CreateSession(date, access.TimeZone);

        return await OpenAsync(groupId, session, access.TimeZone, cancellationToken);
    }

    /// <summary>Admin: opens a one-off session (e.g. an extra game before the holidays).</summary>
    [HttpPost]
    public async Task<ActionResult<SessionDetailsResponse>> OpenOneOff(Guid groupId, OpenOneOffSessionRequest request, CancellationToken cancellationToken)
    {
        GroupAccess? access = await GetAccessAsync(groupId, cancellationToken);
        if (access is null)
        {
            return GroupNotFound();
        }

        if (!access.IsAdmin)
        {
            return AdminOnly();
        }

        Session session = new(
            groupId,
            scheduleId: null,
            GroupTime.ToUtc(request.Date, request.StartTime, access.TimeZone),
            TimeSpan.FromMinutes(request.DurationMinutes),
            request.Location,
            request.Capacity);

        return await OpenAsync(groupId, session, access.TimeZone, cancellationToken);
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
        {
            return GroupNotFound();
        }

        Session? session = await LoadSessionAsync(groupId, sessionId, cancellationToken);
        if (session is null)
        {
            return SessionNotFound();
        }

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
        {
            return GroupNotFound();
        }

        Session? session = await LoadSessionAsync(groupId, sessionId, cancellationToken);
        if (session is null)
        {
            return SessionNotFound();
        }

        Guid? movedUp = session.Unregister(currentUser.Id, UtcNow());
        await db.SaveChangesAsync(cancellationToken);

        if (movedUp is not null)
        {
            // TODO: push notification "You're in!" once notifications exist.
            logger.LogInformation("User {UserId} moved up from the waiting list for session {SessionId}", movedUp, sessionId);
        }

        return (await LoadDetailsAsync(groupId, sessionId, access.TimeZone, cancellationToken))!;
    }

    /// <summary>Admin: cancels the session (e.g. hall unavailable). Sign-ups are kept in case it is reopened.</summary>
    [HttpPost("{sessionId:guid}/cancel")]
    public async Task<ActionResult<SessionDetailsResponse>> Cancel(Guid groupId, Guid sessionId, CancellationToken cancellationToken)
    {
        GroupAccess? access = await GetAccessAsync(groupId, cancellationToken);
        if (access is null)
        {
            return GroupNotFound();
        }

        if (!access.IsAdmin)
        {
            return AdminOnly();
        }

        Session? session = await LoadSessionAsync(groupId, sessionId, cancellationToken);
        if (session is null)
        {
            return SessionNotFound();
        }

        session.Cancel();
        await db.SaveChangesAsync(cancellationToken);

        return (await LoadDetailsAsync(groupId, sessionId, access.TimeZone, cancellationToken))!;
    }

    /// <summary>Admin: undoes a cancellation. The line-up comes back as it was.</summary>
    [HttpPost("{sessionId:guid}/reopen")]
    public async Task<ActionResult<SessionDetailsResponse>> Reopen(Guid groupId, Guid sessionId, CancellationToken cancellationToken)
    {
        GroupAccess? access = await GetAccessAsync(groupId, cancellationToken);
        if (access is null)
        {
            return GroupNotFound();
        }

        if (!access.IsAdmin)
        {
            return AdminOnly();
        }

        Session? session = await LoadSessionAsync(groupId, sessionId, cancellationToken);
        if (session is null)
        {
            return SessionNotFound();
        }

        session.Reopen(UtcNow());
        await db.SaveChangesAsync(cancellationToken);

        return (await LoadDetailsAsync(groupId, sessionId, access.TimeZone, cancellationToken))!;
    }

    /// <summary>
    /// Admin: changes the date, start time, duration, location or capacity of this one session
    /// (the weekly schedule stays the same). Sign-ups are kept.
    /// </summary>
    [HttpPut("{sessionId:guid}")]
    public async Task<ActionResult<SessionDetailsResponse>> Update(Guid groupId, Guid sessionId, UpdateSessionRequest request, CancellationToken cancellationToken)
    {
        GroupAccess? access = await GetAccessAsync(groupId, cancellationToken);
        if (access is null)
        {
            return GroupNotFound();
        }

        if (!access.IsAdmin)
        {
            return AdminOnly();
        }

        Session? session = await LoadSessionAsync(groupId, sessionId, cancellationToken);
        if (session is null)
        {
            return SessionNotFound();
        }

        DateTime startsAtUtc = GroupTime.ToUtc(request.Date, request.StartTime, access.TimeZone);

        // Still one session per group per start time.
        bool clash = await db.Sessions.AnyAsync(
            s => s.GroupId == groupId && s.Id != sessionId && s.StartsAtUtc == startsAtUtc,
            cancellationToken);
        if (clash)
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "Another session already starts at that time.");
        }

        session.UpdateDetails(
            startsAtUtc,
            TimeSpan.FromMinutes(request.DurationMinutes),
            request.Location,
            request.Capacity,
            UtcNow());
        await db.SaveChangesAsync(cancellationToken);

        return (await LoadDetailsAsync(groupId, sessionId, access.TimeZone, cancellationToken))!;
    }

    // ---- Opening ----

    private async Task<ActionResult<SessionDetailsResponse>> OpenAsync(Guid groupId, Session session, TimeZoneInfo timeZone, CancellationToken cancellationToken)
    {
        if (session.StartsAtUtc <= UtcNow())
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "A session can only be opened for a time in the future.");
        }

        // One session per group per start time (this also blocks opening the same week twice).
        bool exists = await db.Sessions.AnyAsync(
            s => s.GroupId == groupId && s.StartsAtUtc == session.StartsAtUtc,
            cancellationToken);
        if (exists)
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "A session at this time is already open (or was cancelled).");
        }

        db.Sessions.Add(session);
        await db.SaveChangesAsync(cancellationToken);

        SessionDetailsResponse details = (await LoadDetailsAsync(groupId, session.Id, timeZone, cancellationToken))!;
        return CreatedAtAction(nameof(Get), new { groupId, sessionId = session.Id }, details);
    }

    /// <summary>Does the schedule already have a session (open or cancelled) on that local day?</summary>
    private Task<bool> ScheduleHasSessionOnAsync(Guid scheduleId, DateOnly date, TimeZoneInfo timeZone, CancellationToken cancellationToken)
    {
        DateTime dayStartUtc = GroupTime.ToUtc(date, TimeOnly.MinValue, timeZone);
        DateTime dayEndUtc = GroupTime.ToUtc(date.AddDays(1), TimeOnly.MinValue, timeZone);

        return db.Sessions.AnyAsync(
            s => s.ScheduleId == scheduleId && s.StartsAtUtc >= dayStartUtc && s.StartsAtUtc < dayEndUtc,
            cancellationToken);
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
        {
            return null;
        }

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
        {
            return null;
        }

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

    // ---- Helpers ----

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
