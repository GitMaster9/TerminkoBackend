namespace TerminkoBackend.Domain;

public class User
{
    public const int DisplayNameMaxLength = 50;
    public const int EmailMaxLength = 256;

    public Guid Id { get; private set; }
    public string DisplayName { get; private set; } = null!;
    public string Email { get; private set; } = null!;
    public DateTime CreatedAtUtc { get; private set; }

    // Required by EF Core.
    private User() { }

    public User(string displayName, string email)
    {
        Id = Guid.CreateVersion7();
        SetDisplayName(displayName);
        SetEmail(email);
        CreatedAtUtc = DateTime.UtcNow;
    }

    public void Rename(string displayName) => SetDisplayName(displayName);

    /// <summary>The form emails are stored in, so lookups match "Ivan@Mail.com" and "ivan@mail.com".</summary>
    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private void SetDisplayName(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
        {
            throw new ArgumentException("Display name must not be empty.", nameof(displayName));
        }

        string trimmed = displayName.Trim();
        if (trimmed.Length > DisplayNameMaxLength)
        {
            throw new ArgumentException($"Display name can have at most {DisplayNameMaxLength} characters.", nameof(displayName));
        }

        DisplayName = trimmed;
    }

    private void SetEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            throw new ArgumentException("Email must not be empty.", nameof(email));
        }

        string normalized = NormalizeEmail(email);
        if (normalized.Length > EmailMaxLength || !normalized.Contains('@'))
        {
            throw new ArgumentException("Email is not valid.", nameof(email));
        }

        Email = normalized;
    }
}
