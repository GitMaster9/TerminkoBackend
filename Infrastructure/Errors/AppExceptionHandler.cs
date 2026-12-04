using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TerminkoBackend.Domain;

namespace TerminkoBackend.Infrastructure.Errors;

/// <summary>
/// Turns known exceptions into ProblemDetails responses, so controllers can just
/// call domain methods and let broken rules bubble up:
///   ArgumentException                      -> 400 (invalid input, e.g. empty name)
///   DomainException                        -> 409 (business rule, e.g. already a member)
///   unique constraint violation in the DB  -> 409 (e.g. two identical requests at once)
/// Anything else stays a 500.
/// </summary>
public class AppExceptionHandler(IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        (int statusCode, string title, string detail) = exception switch
        {
            ArgumentException ex => (StatusCodes.Status400BadRequest, "Invalid request", ex.Message),
            DomainException ex => (StatusCodes.Status409Conflict, "Conflict", ex.Message),
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } }
                => (StatusCodes.Status409Conflict, "Conflict", "This already exists. Please refresh and try again."),
            _ => (0, "", "")
        };

        if (statusCode == 0)
        {
            return false;
        }

        httpContext.Response.StatusCode = statusCode;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = statusCode,
                Title = title,
                Detail = detail
            }
        });
    }
}
