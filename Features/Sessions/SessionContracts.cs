using TerminkoBackend.Domain;

namespace TerminkoBackend.Features.Sessions;

public enum ParticipationStatus
{
    NotSignedUp = 0,
    Confirmed = 1,
    Waitlisted = 2
}

// ---- Requests ----

/// <summary>Edit an open session. All fields are required (send the current value to keep one).</summary>
/// <param name="Date">Local date in the group's time zone, e.g. "2026-12-08".</param>
/// <param name="StartTime">Local time, e.g. "20:30".</param>
public record UpdateSessionRequest(
    DateOnly Date,
    TimeOnly StartTime,
    int DurationMinutes,
    string Location,
    int Capacity);

/// <summary>Open a session from a weekly schedule.</summary>
/// <param name="Date">Local date, e.g. "2026-12-08". Must fall on the schedule's day.
/// Omit to open the next week that isn't open yet.</param>
public record OpenFromScheduleRequest(Guid ScheduleId, DateOnly? Date);

/// <summary>Open a one-off session that isn't part of a weekly schedule.</summary>
/// <param name="Date">Local date in the group's time zone, e.g. "2026-12-12".</param>
/// <param name="StartTime">Local time, e.g. "18:00".</param>
public record OpenOneOffSessionRequest(
    DateOnly Date,
    TimeOnly StartTime,
    int DurationMinutes,
    string Location,
    int Capacity);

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
