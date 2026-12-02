namespace TerminkoBackend.Infrastructure.Auth;

/// <summary>
/// The signed-in user of the current request. Endpoints depend only on this,
/// never on headers or claims, so the authentication method can be swapped.
/// </summary>
public interface ICurrentUser
{
    Guid Id { get; }
    string Email { get; }
}
