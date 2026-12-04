using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TerminkoBackend.Domain;
using TerminkoBackend.Infrastructure.Auth;
using TerminkoBackend.Infrastructure.Persistence;

namespace TerminkoBackend.Features.Schedules;

/// <summary>
/// Weekly schedules of a group: templates an admin opens sessions from
/// (POST /groups/{groupId}/sessions/from-schedule). Members can read them, admins can change them.
/// Changing or pausing a schedule doesn't touch sessions that are already open;
/// it only affects sessions opened afterwards.
/// </summary>
[ApiController]
[Authorize]
[Route("groups/{groupId:guid}/schedules")]
public class SchedulesController(AppDbContext db, ICurrentUser currentUser) : ControllerBase
{
    /// <summary>All schedules of the group, including paused ones, Monday first.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ScheduleResponse>>> GetAll(Guid groupId, CancellationToken cancellationToken)
    {
        Group? group = await LoadGroupAsync(groupId, cancellationToken);
        if (group is null || !group.IsMember(currentUser.Id))
        {
            return GroupNotFound();
        }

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
        {
            return GroupNotFound();
        }

        Schedule? schedule = await LoadScheduleAsync(groupId, scheduleId, cancellationToken);
        return schedule is null ? ScheduleNotFound() : ScheduleResponse.From(schedule);
    }

    /// <summary>Admin: adds a weekly schedule. No sessions are created until an admin opens one.</summary>
    [HttpPost]
    public async Task<ActionResult<ScheduleResponse>> Create(Guid groupId, ScheduleRequest request, CancellationToken cancellationToken)
    {
        Group? group = await LoadGroupAsync(groupId, cancellationToken);
        if (group is null || !group.IsMember(currentUser.Id))
        {
            return GroupNotFound();
        }

        if (!group.IsAdmin(currentUser.Id))
        {
            return AdminOnly();
        }

        Schedule schedule = new(
            groupId,
            request.DayOfWeek,
            request.StartTime,
            TimeSpan.FromMinutes(request.DurationMinutes),
            request.Location,
            request.Capacity);

        db.Schedules.Add(schedule);
        await db.SaveChangesAsync(cancellationToken);

        return CreatedAtAction(nameof(Get), new { groupId, scheduleId = schedule.Id }, ScheduleResponse.From(schedule));
    }

    /// <summary>Admin: changes the schedule. Sessions already open keep their own details.</summary>
    [HttpPut("{scheduleId:guid}")]
    public async Task<ActionResult<ScheduleResponse>> Update(Guid groupId, Guid scheduleId, ScheduleRequest request, CancellationToken cancellationToken)
    {
        Group? group = await LoadGroupAsync(groupId, cancellationToken);
        if (group is null || !group.IsMember(currentUser.Id))
        {
            return GroupNotFound();
        }

        if (!group.IsAdmin(currentUser.Id))
        {
            return AdminOnly();
        }

        Schedule? schedule = await LoadScheduleAsync(groupId, scheduleId, cancellationToken);
        if (schedule is null)
        {
            return ScheduleNotFound();
        }

        schedule.Update(
            request.DayOfWeek,
            request.StartTime,
            TimeSpan.FromMinutes(request.DurationMinutes),
            request.Location,
            request.Capacity);

        await db.SaveChangesAsync(cancellationToken);
        return ScheduleResponse.From(schedule);
    }

    /// <summary>Admin: pauses the schedule (e.g. summer break): no sessions can be opened from it.</summary>
    [HttpPost("{scheduleId:guid}/deactivate")]
    public async Task<ActionResult<ScheduleResponse>> Deactivate(Guid groupId, Guid scheduleId, CancellationToken cancellationToken) =>
        await SetActiveAsync(groupId, scheduleId, active: false, cancellationToken);

    /// <summary>Admin: resumes the schedule.</summary>
    [HttpPost("{scheduleId:guid}/activate")]
    public async Task<ActionResult<ScheduleResponse>> Activate(Guid groupId, Guid scheduleId, CancellationToken cancellationToken) =>
        await SetActiveAsync(groupId, scheduleId, active: true, cancellationToken);

    // ---- Helpers ----

    private async Task<ActionResult<ScheduleResponse>> SetActiveAsync(Guid groupId, Guid scheduleId, bool active, CancellationToken cancellationToken)
    {
        Group? group = await LoadGroupAsync(groupId, cancellationToken);
        if (group is null || !group.IsMember(currentUser.Id))
        {
            return GroupNotFound();
        }

        if (!group.IsAdmin(currentUser.Id))
        {
            return AdminOnly();
        }

        Schedule? schedule = await LoadScheduleAsync(groupId, scheduleId, cancellationToken);
        if (schedule is null)
        {
            return ScheduleNotFound();
        }

        if (active)
        {
            schedule.Activate();
        }
        else
        {
            schedule.Deactivate();
        }

        await db.SaveChangesAsync(cancellationToken);
        return ScheduleResponse.From(schedule);
    }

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
