using TerminkoBackend.Domain;

namespace TerminkoBackend.Features.Sessions;

public enum ParticipationStatus
{
    NotSignedUp = 0,
    Confirmed = 1,
    Waitlisted = 2
}

// ---- Requests ----

public record ChangeCapacityRequest(int Capacity);

// ---- Responses ----
// Times are in the group's time zone with the offset included,
// e.g. "2026-12-08T20:00:00+01:00", so the app can show them as-is.

/// <param name="Position">1-based position in the whole queue (e.g. 13 = 1st on the waiting list when capacity is 12).</param>
public record MyParticipationResponse(ParticipationStatus Status, int? Position);

public record SessionSummaryResponse(
    Guid Id,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string Location,
    int Capacity,
    SessionStatus Status,
    bool IsOpen,
    int ConfirmedCount,
    int WaitlistCount,
    MyParticipationResponse Me);

public record ParticipantResponse(
    int Position,
    Guid UserId,
    string DisplayName,
    DateTime RegisteredAtUtc);

public record SessionDetailsResponse(
    Guid Id,
    Guid? ScheduleId,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string Location,
    int Capacity,
    SessionStatus Status,
    bool IsOpen,
    MyParticipationResponse Me,
    IReadOnlyList<ParticipantResponse> Confirmed,
    IReadOnlyList<ParticipantResponse> Waitlist);
