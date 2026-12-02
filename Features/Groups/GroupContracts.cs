using TerminkoBackend.Domain;

namespace TerminkoBackend.Features.Groups;

// ---- Requests ----

/// <param name="TimeZoneId">IANA id, e.g. "Europe/Zagreb". Defaults to Europe/Zagreb.</param>
public record CreateGroupRequest(string Name, string? TimeZoneId);

public record UpdateGroupRequest(string Name, string TimeZoneId);

public record JoinGroupRequest(string InviteCode);

public record ChangeMemberRoleRequest(GroupRole Role);

// ---- Responses ----

public record GroupSummaryResponse(
    Guid Id,
    string Name,
    GroupRole MyRole,
    int MemberCount);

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
