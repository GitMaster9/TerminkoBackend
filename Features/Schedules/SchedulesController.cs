using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TerminkoBackend.Domain;
using TerminkoBackend.Infrastructure.Auth;
using TerminkoBackend.Infrastructure.Jobs;
using TerminkoBackend.Infrastructure.Persistence;

namespace TerminkoBackend.Features.Schedules;

/// <summary>
/// Weekly schedules of a group. Members can read them, admins can change them.
/// Every change is applied to the group's upcoming sessions right away
/// (see <see cref="SyncUpcomingSessionsAsync"/>), and missing sessions are generated
/// immediately instead of waiting for the hourly job.
/// </summary>
[ApiController]
[Authorize]
[Route("groups/{groupId:guid}/schedules")]
public class SchedulesController(
    AppDbContext db,
    ICurrentUser currentUser,
    SessionGenerator sessionGenerator,
    TimeProvider timeProvider) : ControllerBase
{
    /// <summary>All schedules of the group, including inactive ones, Monday first.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ScheduleResponse>>> GetAll(Guid groupId, CancellationToken cancellationToken)
    {
        Group? group = await LoadGroupAsync(groupId, cancellationToken);
        if (group is null || !group.IsMember(currentUser.Id))
            return GroupNotFound();

        List<Schedule> schedules = await db.Schedules
            .AsNoTracking()
            .Where(s => s.GroupId == groupId)
            .ToListAsync(cancellationToken);

        return schedules
            .OrderBy(s => MondayFirst(s.DayOfWeek))
            .ThenBy(s => s.StartTime)
            .Select(ScheduleResponse.From)
            .ToList();
    }

    [HttpGet("{scheduleId:guid}")]
    public async Task<ActionResult<ScheduleResponse>> Get(Guid groupId, Guid scheduleId, CancellationToken cancellationToken)
    {
        Group? group = await LoadGroupAsync(groupId, cancellationToken);
        if (group is null || !group.IsMember(currentUser.Id))
            return GroupNotFound();

        Schedule? schedule = await LoadScheduleAsync(groupId, scheduleId, cancellationToken);
        return schedule is null ? ScheduleNotFound() : ScheduleResponse.From(schedule);
    }

    /// <summary>Admin: adds a weekly schedule. Its upcoming sessions are created immediately.</summary>
    [HttpPost]
    public async Task<ActionResult<ScheduleResponse>> Create(Guid groupId, ScheduleRequest request, CancellationToken cancellationToken)
    {
        Group? group = await LoadGroupAsync(groupId, cancellationToken);
        if (group is null || !group.IsMember(currentUser.Id))
            return GroupNotFound();
        if (!group.IsAdmin(currentUser.Id))
            return AdminOnly();

        Schedule schedule = new(
            groupId,
            request.DayOfWeek,
            request.StartTime,
            TimeSpan.FromMinutes(request.DurationMinutes),
            request.Location,
            request.Capacity);

        db.Schedules.Add(schedule);
        await db.SaveChangesAsync(cancellationToken);

        await sessionGenerator.GenerateAsync(schedule.Id, cancellationToken);

        return CreatedAtAction(nameof(Get), new { groupId, scheduleId = schedule.Id }, ScheduleResponse.From(schedule));
    }

    /// <summary>
    /// Admin: changes the schedule. Upcoming sessions follow the change:
    /// same day and time → updated in place, sign-ups kept;
    /// different day or time → empty sessions are replaced, sessions with sign-ups are cancelled.
    /// </summary>
    [HttpPut("{scheduleId:guid}")]
    public async Task<ActionResult<ScheduleResponse>> Update(Guid groupId, Guid scheduleId, ScheduleRequest request, CancellationToken cancellationToken)
    {
        Group? group = await LoadGroupAsync(groupId, cancellationToken);
        if (group is null || !group.IsMember(currentUser.Id))
            return GroupNotFound();
        if (!group.IsAdmin(currentUser.Id))
            return AdminOnly();

        Schedule? schedule = await LoadScheduleAsync(groupId, scheduleId, cancellationToken);
        if (schedule is null)
            return ScheduleNotFound();

        bool startChanged = schedule.DayOfWeek != request.DayOfWeek || schedule.StartTime != request.StartTime;

        schedule.Update(
            request.DayOfWeek,
            request.StartTime,
            TimeSpan.FromMinutes(request.DurationMinutes),
            request.Location,
            request.Capacity);

        await SyncUpcomingSessionsAsync(schedule, startChanged, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        if (schedule.IsActive)
            await sessionGenerator.GenerateAsync(schedule.Id, cancellationToken);

        return ScheduleResponse.From(schedule);
    }

    /// <summary>
    /// Admin: stops the schedule (e.g. summer break). Upcoming sessions nobody signed up for are removed;
    /// sessions with sign-ups stay, and an admin can cancel them one by one.
    /// </summary>
    [HttpPost("{scheduleId:guid}/deactivate")]
    public async Task<ActionResult<ScheduleResponse>> Deactivate(Guid groupId, Guid scheduleId, CancellationToken cancellationToken)
    {
        Group? group = await LoadGroupAsync(groupId, cancellationToken);
        if (group is null || !group.IsMember(currentUser.Id))
            return GroupNotFound();
        if (!group.IsAdmin(currentUser.Id))
            return AdminOnly();

        Schedule? schedule = await LoadScheduleAsync(groupId, scheduleId, cancellationToken);
        if (schedule is null)
            return ScheduleNotFound();

        schedule.Deactivate();

        foreach (Session session in await LoadUpcomingSessionsAsync(schedule.Id, cancellationToken))
        {
            if (!HasSignUps(session))
                db.Sessions.Remove(session);
        }

        await db.SaveChangesAsync(cancellationToken);
        return ScheduleResponse.From(schedule);
    }

    /// <summary>Admin: resumes the schedule. Its upcoming sessions are created immediately.</summary>
    [HttpPost("{scheduleId:guid}/activate")]
    public async Task<ActionResult<ScheduleResponse>> Activate(Guid groupId, Guid scheduleId, CancellationToken cancellationToken)
    {
        Group? group = await LoadGroupAsync(groupId, cancellationToken);
        if (group is null || !group.IsMember(currentUser.Id))
            return GroupNotFound();
        if (!group.IsAdmin(currentUser.Id))
            return AdminOnly();

        Schedule? schedule = await LoadScheduleAsync(groupId, scheduleId, cancellationToken);
        if (schedule is null)
            return ScheduleNotFound();

        schedule.Activate();
        await db.SaveChangesAsync(cancellationToken);

        await sessionGenerator.GenerateAsync(schedule.Id, cancellationToken);

        return ScheduleResponse.From(schedule);
    }

    // ---- Keeping upcoming sessions in line with the schedule ----

    private async Task SyncUpcomingSessionsAsync(Schedule schedule, bool startChanged, CancellationToken cancellationToken)
    {
        DateTime utcNow = timeProvider.GetUtcNow().UtcDateTime;

        foreach (Session session in await LoadUpcomingSessionsAsync(schedule.Id, cancellationToken))
        {
            if (!startChanged)
            {
                // Same day and time: just copy the new details, sign-ups stay.
                session.UpdateDetails(schedule.Duration, schedule.Location, schedule.Capacity, utcNow);
            }
            else if (!HasSignUps(session))
            {
                // Nobody signed up: remove it, the generator creates the session at the new time.
                db.Sessions.Remove(session);
            }
            else
            {
                // Players signed up for that day and time: don't move them silently.
                // Cancel it and unlink it, so it doesn't block the new session.
                session.Cancel();
                session.DetachFromSchedule();
            }
        }
    }

    private Task<List<Session>> LoadUpcomingSessionsAsync(Guid scheduleId, CancellationToken cancellationToken)
    {
        DateTime utcNow = timeProvider.GetUtcNow().UtcDateTime;

        return db.Sessions
            .Include(s => s.Registrations)
            .Where(s => s.ScheduleId == scheduleId
                        && s.Status == SessionStatus.Scheduled
                        && s.StartsAtUtc > utcNow)
            .ToListAsync(cancellationToken);
    }

    private static bool HasSignUps(Session session) => session.Registrations.Any(r => r.IsActive);

    // ---- Helpers ----

    private Task<Group?> LoadGroupAsync(Guid groupId, CancellationToken cancellationToken) =>
        db.Groups
            .AsNoTracking()
            .Include(g => g.Members)
            .SingleOrDefaultAsync(g => g.Id == groupId, cancellationToken);

    private Task<Schedule?> LoadScheduleAsync(Guid groupId, Guid scheduleId, CancellationToken cancellationToken) =>
        db.Schedules.SingleOrDefaultAsync(s => s.Id == scheduleId && s.GroupId == groupId, cancellationToken);

    // DayOfWeek starts with Sunday = 0; this puts Monday first.
    private static int MondayFirst(DayOfWeek day) => ((int)day + 6) % 7;

    private ObjectResult GroupNotFound() =>
        Problem(statusCode: StatusCodes.Status404NotFound, title: "Group not found.");

    private ObjectResult ScheduleNotFound() =>
        Problem(statusCode: StatusCodes.Status404NotFound, title: "Schedule not found.");

    private ObjectResult AdminOnly() =>
        Problem(statusCode: StatusCodes.Status403Forbidden, title: "Only group admins can do this.");
}
