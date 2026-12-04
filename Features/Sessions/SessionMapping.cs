using TerminkoBackend.Domain;

namespace TerminkoBackend.Features.Sessions;

/// <summary>Turns sessions into API values. Shared by every endpoint that returns sessions.</summary>
public static class SessionMapping
{
    /// <summary>A UTC time shown in the group's time zone, with the offset, e.g. 2026-12-08T20:00:00+01:00.</summary>
    public static DateTimeOffset ToGroupTime(DateTime utc, TimeZoneInfo timeZone) =>
        TimeZoneInfo.ConvertTime(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)), timeZone);

    /// <summary>Whether the user is confirmed, on the waiting list or not signed up, and their position.</summary>
    public static MyParticipationResponse GetMyParticipation(Session session, Guid userId)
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

    /// <summary>How many players are confirmed and how many are waiting. Needs the registrations loaded.</summary>
    public static (int Confirmed, int Waiting) CountLineUp(Session session)
    {
        int active = session.Registrations.Count(r => r.IsActive);
        return (Math.Min(active, session.Capacity), Math.Max(0, active - session.Capacity));
    }
}
