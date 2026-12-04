namespace TerminkoBackend.Features.Invites;

/// <summary>What someone sees before joining. Deliberately no member names and no group id.</summary>
public record InvitePreviewResponse(
    string GroupName,
    int MemberCount,
    IReadOnlyList<InviteScheduleResponse> Schedules,
    bool AlreadyMember);

public record InviteScheduleResponse(
    DayOfWeek DayOfWeek,
    TimeOnly StartTime,
    string Location);
