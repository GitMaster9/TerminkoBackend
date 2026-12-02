namespace TerminkoBackend.Domain;

/// <summary>
/// The weekly pattern of a group, e.g. "every Tuesday at 20:00, 90 min, 12 players".
/// Times are local to the group's time zone; concrete sessions are created from it.
/// </summary>
public class Schedule
{
    public Guid Id { get; private set; }
    public Guid GroupId { get; private set; }
    public DayOfWeek DayOfWeek { get; private set; }
    public TimeOnly StartTime { get; private set; }
    public TimeSpan Duration { get; private set; }
    public string Location { get; private set; } = null!;
    public int Capacity { get; private set; }
    public bool IsActive { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    // Required by EF Core.
    private Schedule() { }

    public Schedule(Guid groupId, DayOfWeek dayOfWeek, TimeOnly startTime, TimeSpan duration, string location, int capacity)
    {
        Id = Guid.CreateVersion7();
        GroupId = groupId;
        Update(dayOfWeek, startTime, duration, location, capacity);
        IsActive = true;
        CreatedAtUtc = DateTime.UtcNow;
    }

    /// <summary>Changes the pattern. Sessions that already exist keep their own values.</summary>
    public void Update(DayOfWeek dayOfWeek, TimeOnly startTime, TimeSpan duration, string location, int capacity)
    {
        if (!Enum.IsDefined(dayOfWeek))
            throw new ArgumentException("Invalid day of week.", nameof(dayOfWeek));

        DayOfWeek = dayOfWeek;
        StartTime = startTime;
        Duration = Session.ValidateDuration(duration);
        Location = Session.ValidateLocation(location);
        Capacity = Session.ValidateCapacity(capacity);
    }

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;

    /// <summary>
    /// Creates the session for the given local date, converting the local start time
    /// to UTC with the group's time zone (so 20:00 stays 20:00 across DST changes).
    /// </summary>
    public Session CreateSession(DateOnly localDate, TimeZoneInfo timeZone)
    {
        if (!IsActive)
            throw new DomainException("Schedule is not active.");

        if (localDate.DayOfWeek != DayOfWeek)
            throw new ArgumentException($"{localDate} is not a {DayOfWeek}.", nameof(localDate));

        DateTime localStart = localDate.ToDateTime(StartTime, DateTimeKind.Unspecified);

        // On the night clocks jump forward, e.g. 02:30 doesn't exist: start an hour later.
        if (timeZone.IsInvalidTime(localStart))
            localStart = localStart.AddHours(1);

        DateTime startsAtUtc = TimeZoneInfo.ConvertTimeToUtc(localStart, timeZone);

        return new Session(GroupId, Id, startsAtUtc, Duration, Location, Capacity);
    }
}
