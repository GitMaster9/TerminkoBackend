using TerminkoBackend.Domain;
using TerminkoBackend.Features.Sessions;

namespace TerminkoBackend.Features.Groups;

// ---- Requests ----

/// <param name="TimeZoneId">IANA id, e.g. "Europe/Zagreb". Defaults to Europe/Zagreb.</param>
public record CreateGroupRequest(string Name, string? TimeZoneId);

public record UpdateGroupRequest(string Name, string TimeZoneId);

public record JoinGroupRequest(string InviteCode);

public record ChangeMemberRoleRequest(GroupRole Role);

// ---- Responses ----

/// <param name="NextSession">The earliest open session that hasn't started yet; null when none is open.</param>
public record GroupSummaryResponse(
    Guid Id,
    string Name,
    GroupRole MyRole,
    int MemberCount,
    NextSessionResponse? NextSession);

public record NextSessionResponse(
    Guid SessionId,
    DateTimeOffset StartsAt,
    int Capacity,
    int ConfirmedCount,
    int WaitlistCount,
    MyParticipationResponse Me);

public record GroupDetailsResponse(
    Guid Id,
    string Name,
    string TimeZoneId,
    string InviteCode,
    GroupRole MyRole,
    IReadOnlyList<GroupMemberResponse> Members);

public record GroupMemberResponse(
    Guid UserId,
    string DisplayName,
    GroupRole Role,
    DateTime JoinedAtUtc);

public record InviteCodeResponse(string InviteCode);
