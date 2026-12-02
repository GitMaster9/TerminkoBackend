namespace TerminkoBackend.Domain;

/// <summary>
/// A player's sign-up for a session. Whether the player is confirmed or on the
/// waiting list is not stored: it follows from the order of active registrations
/// and the session's capacity (see <see cref="Session"/>).
/// </summary>
public class Registration
{
    public Guid Id { get; private set; }
    public Guid SessionId { get; private set; }
    public Guid UserId { get; private set; }
    public DateTime RegisteredAtUtc { get; private set; }
    public RegistrationStatus Status { get; private set; }
    public DateTime? CancelledAtUtc { get; private set; }

    public User User { get; private set; } = null!;

    // Required by EF Core.
    private Registration() { }

    // Internal: registrations are created only through Session.
    internal Registration(Guid sessionId, Guid userId, DateTime utcNow)
    {
        Id = Guid.CreateVersion7();
        SessionId = sessionId;
        UserId = userId;
        RegisteredAtUtc = utcNow;
        Status = RegistrationStatus.Active;
    }

    public bool IsActive => Status == RegistrationStatus.Active;

    internal void Cancel(DateTime utcNow)
    {
        Status = RegistrationStatus.Cancelled;
        CancelledAtUtc = utcNow;
    }

    // Signing up again after cancelling puts the player at the end of the queue.
    internal void Reactivate(DateTime utcNow)
    {
        Status = RegistrationStatus.Active;
        RegisteredAtUtc = utcNow;
        CancelledAtUtc = null;
    }
}
