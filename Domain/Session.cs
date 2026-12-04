namespace TerminkoBackend.Domain;

/// <summary>
/// One concrete occurrence, e.g. "Tuesday 8 Dec 2026, 20:00".
/// Active registrations are ordered by sign-up time: the first <see cref="Capacity"/>
/// players are confirmed, everyone after them is on the waiting list.
/// </summary>
public class Session
{
    public const int LocationMaxLength = 120;
    public const int MinCapacity = 2;
    public const int MaxCapacity = 50;
    public static readonly TimeSpan MinDuration = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan MaxDuration = TimeSpan.FromHours(8);

    private readonly List<Registration> _registrations = [];

    public Guid Id { get; private set; }
    public Guid GroupId { get; private set; }
    // Null for one-off sessions that don't come from a weekly schedule.
    public Guid? ScheduleId { get; private set; }
    public DateTime StartsAtUtc { get; private set; }
    public TimeSpan Duration { get; private set; }
    public string Location { get; private set; } = null!;
    public int Capacity { get; private set; }
    public SessionStatus Status { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public IReadOnlyCollection<Registration> Registrations => _registrations.AsReadOnly();

    public DateTime EndsAtUtc => StartsAtUtc + Duration;

    // Required by EF Core.
    private Session() { }

    public Session(Guid groupId, Guid? scheduleId, DateTime startsAtUtc, TimeSpan duration, string location, int capacity)
    {
        if (startsAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Start time must be in UTC.", nameof(startsAtUtc));

        Id = Guid.CreateVersion7();
        GroupId = groupId;
        ScheduleId = scheduleId;
        StartsAtUtc = startsAtUtc;
        Duration = ValidateDuration(duration);
        Location = ValidateLocation(location);
        Capacity = ValidateCapacity(capacity);
        Status = SessionStatus.Scheduled;
        CreatedAtUtc = DateTime.UtcNow;
    }

    // ---- Reading the line-up ----

    public IReadOnlyList<Registration> GetActiveRegistrations() =>
        _registrations
            .Where(r => r.IsActive)
            .OrderBy(r => r.RegisteredAtUtc)
            .ThenBy(r => r.Id)
            .ToList();

    public IReadOnlyList<Registration> GetConfirmed() =>
        GetActiveRegistrations().Take(Capacity).ToList();

    public IReadOnlyList<Registration> GetWaitlist() =>
        GetActiveRegistrations().Skip(Capacity).ToList();

    public bool IsFull => _registrations.Count(r => r.IsActive) >= Capacity;

    /// <summary>1-based position among active registrations, or null if not signed up.</summary>
    public int? GetPosition(Guid userId)
    {
        IReadOnlyList<Registration> active = GetActiveRegistrations();
        for (int i = 0; i < active.Count; i++)
        {
            if (active[i].UserId == userId)
                return i + 1;
        }

        return null;
    }

    public bool IsConfirmed(Guid userId) => GetPosition(userId) is int position && position <= Capacity;

    // ---- Signing up / cancelling ----

    /// <summary>
    /// Signs the player up. Never rejected because the session is full:
    /// the player simply lands on the waiting list.
    /// Group membership is checked by the caller (Session doesn't know the members).
    /// </summary>
    public Registration Register(Guid userId, DateTime utcNow)
    {
        EnsureOpen(utcNow);

        Registration? existing = _registrations.SingleOrDefault(r => r.UserId == userId);
        if (existing is not null)
        {
            if (existing.IsActive)
                throw new DomainException("You are already signed up for this session.");

            existing.Reactivate(utcNow);
            return existing;
        }

        Registration registration = new(Id, userId, utcNow);
        _registrations.Add(registration);
        return registration;
    }

    /// <summary>
    /// Cancels the player's sign-up.
    /// Returns the id of the player who moved from the waiting list into the
    /// confirmed group as a result (for notifications), or null if nobody moved up.
    /// </summary>
    public Guid? Unregister(Guid userId, DateTime utcNow)
    {
        EnsureOpen(utcNow);

        Registration registration = _registrations.SingleOrDefault(r => r.UserId == userId && r.IsActive)
            ?? throw new DomainException("You are not signed up for this session.");

        bool wasConfirmed = IsConfirmed(userId);
        Registration? firstWaiting = GetWaitlist().FirstOrDefault();

        registration.Cancel(utcNow);

        return wasConfirmed ? firstWaiting?.UserId : null;
    }

    // ---- Admin actions ----

    /// <summary>
    /// Raising capacity moves players up from the waiting list automatically;
    /// lowering it moves the last confirmed players back onto the waiting list.
    /// </summary>
    public void ChangeCapacity(int capacity, DateTime utcNow)
    {
        EnsureOpen(utcNow);
        Capacity = ValidateCapacity(capacity);
    }

    public void Cancel()
    {
        Status = SessionStatus.Cancelled;
    }

    /// <summary>
    /// Copies new details from the weekly schedule to this upcoming session.
    /// Sign-ups are kept; a lower capacity moves the last confirmed players to the waiting list.
    /// </summary>
    public void UpdateDetails(TimeSpan duration, string location, int capacity, DateTime utcNow)
    {
        EnsureOpen(utcNow);
        Duration = ValidateDuration(duration);
        Location = ValidateLocation(location);
        Capacity = ValidateCapacity(capacity);
    }

    /// <summary>
    /// Unlinks the session from its schedule (it becomes a one-off). Used when the schedule
    /// moves to another day/time, so the old session doesn't block the generator.
    /// </summary>
    public void DetachFromSchedule()
    {
        ScheduleId = null;
    }

    // ---- Rules ----

    /// <summary>Can players still sign up or cancel?</summary>
    public bool IsOpen(DateTime utcNow) => Status == SessionStatus.Scheduled && utcNow < StartsAtUtc;

    private void EnsureOpen(DateTime utcNow)
    {
        if (Status == SessionStatus.Cancelled)
            throw new DomainException("This session has been cancelled.");

        if (utcNow >= StartsAtUtc)
            throw new DomainException("This session has already started.");
    }

    internal static TimeSpan ValidateDuration(TimeSpan duration)
    {
        if (duration < MinDuration || duration > MaxDuration)
            throw new ArgumentException($"Duration must be between {MinDuration} and {MaxDuration}.", nameof(duration));

        return duration;
    }

    internal static string ValidateLocation(string location)
    {
        if (string.IsNullOrWhiteSpace(location))
            throw new ArgumentException("Location must not be empty.", nameof(location));

        string trimmed = location.Trim();
        if (trimmed.Length > LocationMaxLength)
            throw new ArgumentException($"Location can have at most {LocationMaxLength} characters.", nameof(location));

        return trimmed;
    }

    internal static int ValidateCapacity(int capacity)
    {
        if (capacity < MinCapacity || capacity > MaxCapacity)
            throw new ArgumentException($"Capacity must be between {MinCapacity} and {MaxCapacity}.", nameof(capacity));

        return capacity;
    }
}
