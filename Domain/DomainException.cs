namespace TerminkoBackend.Domain;

/// <summary>
/// Thrown when an operation would break a business rule (e.g. joining a group twice).
/// Will be mapped to HTTP 409 Conflict / 422 later.
/// </summary>
public class DomainException(string message) : Exception(message);
