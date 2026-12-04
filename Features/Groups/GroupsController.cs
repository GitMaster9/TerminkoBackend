using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TerminkoBackend.Domain;
using TerminkoBackend.Infrastructure.Auth;
using TerminkoBackend.Infrastructure.Persistence;
using static TerminkoBackend.Features.Sessions.SessionMapping;

namespace TerminkoBackend.Features.Groups;

/// <summary>
/// Groups and their members.
/// A group a user isn't a member of is reported as 404 (not 403), so group ids can't be probed.
/// Business-rule violations thrown by the domain become 400/409 in AppExceptionHandler.
/// </summary>
[ApiController]
[Authorize]
[Route("groups")]
public class GroupsController(AppDbContext db, ICurrentUser currentUser, TimeProvider timeProvider) : ControllerBase
{
    private const string DefaultTimeZoneId = "Europe/Zagreb";

    /// <summary>Groups I'm a member of, each with its next open session.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<GroupSummaryResponse>>> GetMyGroups(CancellationToken cancellationToken)
    {
        Guid me = currentUser.Id;
        DateTime utcNow = timeProvider.GetUtcNow().UtcDateTime;

        List<MyGroupRow> groups = await (
                from member in db.GroupMembers
                where member.UserId == me
                join g in db.Groups on member.GroupId equals g.Id
                orderby g.Name
                select new MyGroupRow(g.Id, g.Name, member.Role, g.Members.Count, g.TimeZoneId))
            .ToListAsync(cancellationToken);

        List<Guid> groupIds = groups.Select(g => g.Id).ToList();

        // Open sessions that haven't started yet; the earliest one per group is its "next".
        List<Session> upcoming = await db.Sessions
            .AsNoTracking()
            .Include(s => s.Registrations)
            .Where(s => groupIds.Contains(s.GroupId)
                        && s.Status == SessionStatus.Scheduled
                        && s.StartsAtUtc > utcNow)
            .ToListAsync(cancellationToken);

        Dictionary<Guid, Session> nextByGroup = upcoming
            .GroupBy(s => s.GroupId)
            .ToDictionary(g => g.Key, g => g.MinBy(s => s.StartsAtUtc)!);

        return groups
            .Select(g =>
            {
                NextSessionResponse? next = null;
                if (nextByGroup.TryGetValue(g.Id, out Session? session))
                {
                    TimeZoneInfo timeZone = TimeZoneInfo.FindSystemTimeZoneById(g.TimeZoneId);
                    (int confirmed, int waiting) = CountLineUp(session);
                    next = new NextSessionResponse(
                        session.Id,
                        ToGroupTime(session.StartsAtUtc, timeZone),
                        session.Capacity,
                        confirmed,
                        waiting,
                        GetMyParticipation(session, me));
                }

                return new GroupSummaryResponse(g.Id, g.Name, g.MyRole, g.MemberCount, next);
            })
            .ToList();
    }

    /// <summary>Group details with its members.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<GroupDetailsResponse>> Get(Guid id, CancellationToken cancellationToken)
    {
        GroupDetailsResponse? details = await LoadDetailsAsync(id, cancellationToken);
        return details is null ? GroupNotFound() : details;
    }

    /// <summary>Creates a group. The creator becomes its admin.</summary>
    [HttpPost]
    public async Task<ActionResult<GroupDetailsResponse>> Create(CreateGroupRequest request, CancellationToken cancellationToken)
    {
        Group group = new(request.Name, request.TimeZoneId ?? DefaultTimeZoneId, currentUser.Id);

        db.Groups.Add(group);
        await db.SaveChangesAsync(cancellationToken);

        GroupDetailsResponse details = (await LoadDetailsAsync(group.Id, cancellationToken))!;
        return CreatedAtAction(nameof(Get), new { id = group.Id }, details);
    }

    /// <summary>Joins a group with its invite code.</summary>
    [HttpPost("join")]
    public async Task<ActionResult<GroupDetailsResponse>> Join(JoinGroupRequest request, CancellationToken cancellationToken)
    {
        string inviteCode = request.InviteCode.Trim().ToUpperInvariant();

        Group? group = await db.Groups
            .Include(g => g.Members)
            .SingleOrDefaultAsync(g => g.InviteCode == inviteCode, cancellationToken);

        if (group is null)
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Invalid invite code.");
        }

        group.AddMember(currentUser.Id);
        await db.SaveChangesAsync(cancellationToken);

        return (await LoadDetailsAsync(group.Id, cancellationToken))!;
    }

    /// <summary>Admin: renames the group or changes its time zone.</summary>
    [HttpPut("{id:guid}")]
    public async Task<ActionResult<GroupDetailsResponse>> Update(Guid id, UpdateGroupRequest request, CancellationToken cancellationToken)
    {
        Group? group = await LoadGroupAsync(id, cancellationToken);
        if (group is null || !group.IsMember(currentUser.Id))
        {
            return GroupNotFound();
        }

        if (!group.IsAdmin(currentUser.Id))
        {
            return AdminOnly();
        }

        group.Rename(request.Name);
        group.SetTimeZone(request.TimeZoneId);
        await db.SaveChangesAsync(cancellationToken);

        return (await LoadDetailsAsync(id, cancellationToken))!;
    }

    /// <summary>Admin: creates a new invite code. The old one stops working.</summary>
    [HttpPost("{id:guid}/invite-code")]
    public async Task<ActionResult<InviteCodeResponse>> RegenerateInviteCode(Guid id, CancellationToken cancellationToken)
    {
        Group? group = await LoadGroupAsync(id, cancellationToken);
        if (group is null || !group.IsMember(currentUser.Id))
        {
            return GroupNotFound();
        }

        if (!group.IsAdmin(currentUser.Id))
        {
            return AdminOnly();
        }

        group.RegenerateInviteCode();
        await db.SaveChangesAsync(cancellationToken);

        return new InviteCodeResponse(group.InviteCode);
    }

    /// <summary>
    /// Admin: deletes the group with everything in it: members, schedules,
    /// sessions and sign-ups, past ones included. This can't be undone.
    /// </summary>
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        Group? group = await LoadGroupAsync(id, cancellationToken);
        if (group is null || !group.IsMember(currentUser.Id))
        {
            return GroupNotFound();
        }

        if (!group.IsAdmin(currentUser.Id))
        {
            return AdminOnly();
        }

        // The database removes the group's members, schedules, sessions and
        // registrations with it (ON DELETE CASCADE).
        db.Groups.Remove(group);
        await db.SaveChangesAsync(cancellationToken);

        return NoContent();
    }

    /// <summary>Leaves the group. The last admin has to promote someone first (or delete the group).</summary>
    [HttpPost("{id:guid}/leave")]
    public async Task<IActionResult> Leave(Guid id, CancellationToken cancellationToken)
    {
        Group? group = await LoadGroupAsync(id, cancellationToken);
        if (group is null || !group.IsMember(currentUser.Id))
        {
            return GroupNotFound();
        }

        group.RemoveMember(currentUser.Id);
        await CancelUpcomingSignUpsAsync(id, currentUser.Id, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        return NoContent();
    }

    /// <summary>Admin: removes a member from the group.</summary>
    [HttpDelete("{id:guid}/members/{userId:guid}")]
    public async Task<IActionResult> RemoveMember(Guid id, Guid userId, CancellationToken cancellationToken)
    {
        Group? group = await LoadGroupAsync(id, cancellationToken);
        if (group is null || !group.IsMember(currentUser.Id))
        {
            return GroupNotFound();
        }

        if (!group.IsAdmin(currentUser.Id))
        {
            return AdminOnly();
        }

        group.RemoveMember(userId);
        await CancelUpcomingSignUpsAsync(id, userId, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        return NoContent();
    }

    /// <summary>Admin: makes a member an admin, or an admin a regular member.</summary>
    [HttpPut("{id:guid}/members/{userId:guid}/role")]
    public async Task<IActionResult> ChangeMemberRole(Guid id, Guid userId, ChangeMemberRoleRequest request, CancellationToken cancellationToken)
    {
        Group? group = await LoadGroupAsync(id, cancellationToken);
        if (group is null || !group.IsMember(currentUser.Id))
        {
            return GroupNotFound();
        }

        if (!group.IsAdmin(currentUser.Id))
        {
            return AdminOnly();
        }

        group.ChangeRole(userId, request.Role);
        await db.SaveChangesAsync(cancellationToken);

        return NoContent();
    }

    // ---- Helpers ----

    /// <summary>
    /// A player who is no longer in the group can't play: cancel their sign-ups
    /// for upcoming sessions (cancelled ones too, in case they are reopened),
    /// so the waiting list moves up.
    /// </summary>
    private async Task CancelUpcomingSignUpsAsync(Guid groupId, Guid userId, CancellationToken cancellationToken)
    {
        DateTime utcNow = timeProvider.GetUtcNow().UtcDateTime;

        List<Session> sessions = await db.Sessions
            .Include(s => s.Registrations)
            .Where(s => s.GroupId == groupId
                        && s.StartsAtUtc > utcNow
                        && s.Registrations.Any(r => r.UserId == userId && r.Status == RegistrationStatus.Active))
            .ToListAsync(cancellationToken);

        foreach (Session session in sessions)
        {
            session.RemovePlayer(userId, utcNow);
        }
    }

    /// <summary>Loads the group with its members, tracked, for changes.</summary>
    private Task<Group?> LoadGroupAsync(Guid id, CancellationToken cancellationToken) =>
        db.Groups
            .Include(g => g.Members)
            .SingleOrDefaultAsync(g => g.Id == id, cancellationToken);

    /// <summary>Read-only details for the current user, or null if the group doesn't exist or they aren't a member.</summary>
    private async Task<GroupDetailsResponse?> LoadDetailsAsync(Guid id, CancellationToken cancellationToken)
    {
        Group? group = await db.Groups
            .AsNoTracking()
            .Include(g => g.Members)
            .ThenInclude(m => m.User)
            .SingleOrDefaultAsync(g => g.Id == id, cancellationToken);

        GroupMember? me = group?.Members.SingleOrDefault(m => m.UserId == currentUser.Id);
        if (group is null || me is null)
        {
            return null;
        }

        List<GroupMemberResponse> members = group.Members
            .OrderByDescending(m => m.Role)          // admins first
            .ThenBy(m => m.JoinedAtUtc)
            .Select(m => new GroupMemberResponse(m.UserId, m.User.DisplayName, m.Role, m.JoinedAtUtc))
            .ToList();

        return new GroupDetailsResponse(group.Id, group.Name, group.TimeZoneId, group.InviteCode, me.Role, members);
    }

    private sealed record MyGroupRow(Guid Id, string Name, GroupRole MyRole, int MemberCount, string TimeZoneId);

    private ObjectResult GroupNotFound() =>
        Problem(statusCode: StatusCodes.Status404NotFound, title: "Group not found.");

    private ObjectResult AdminOnly() =>
        Problem(statusCode: StatusCodes.Status403Forbidden, title: "Only group admins can do this.");
}
