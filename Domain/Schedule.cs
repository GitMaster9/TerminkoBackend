namespace TerminkoBackend.Domain;

/// <summary>
/// The weekly pattern of a group, e.g. "every Tuesday at 20:00, 90 min, 12 players".
/// Times are local to the group's time zone. It is a template: an admin opens
/// each concrete session from it (nothing is created automatically).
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
        {
            throw new ArgumentException("Invalid day of week.", nameof(dayOfWeek));
        }

        DayOfWeek = dayOfWeek;
        StartTime = startTime;
        Duration = Session.ValidateDuration(duration);
        Location = Session.ValidateLocation(location);
        Capacity = Session.ValidateCapacity(capacity);
    }

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;

    /// <summary>
    /// Creates the session for the given local date (the admin "opens" it).
    /// The local start time is converted to UTC with the group's time zone.
    /// </summary>
    public Session CreateSession(DateOnly localDate, TimeZoneInfo timeZone)
    {
        if (!IsActive)
        {
            throw new DomainException("Schedule is paused. Resume it before opening a session.");
        }

        if (localDate.DayOfWeek != DayOfWeek)
        {
            throw new ArgumentException($"{localDate} is not a {DayOfWeek}.", nameof(localDate));
        }

        DateTime startsAtUtc = GroupTime.ToUtc(localDate, StartTime, timeZone);

        return new Session(GroupId, Id, startsAtUtc, Duration, Location, Capacity);
    }

    /// <summary>
    /// The next date of this schedule whose session hasn't started yet.
    /// Today counts if the start time is still ahead.
    /// </summary>
    public DateOnly GetNextDate(DateTime utcNow, TimeZoneInfo timeZone)
    {
        DateOnly today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utcNow, timeZone));

        // Within 8 days (today .. same weekday next week) there is always one.
        for (int i = 0; i <= 7; i++)
        {
            DateOnly date = today.AddDays(i);
            if (date.DayOfWeek == DayOfWeek && GroupTime.ToUtc(date, StartTime, timeZone) > utcNow)
            {
                return date;
            }
        }

        throw new InvalidOperationException("No upcoming date found.");
    }
}
