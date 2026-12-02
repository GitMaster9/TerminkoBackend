using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using TerminkoBackend.Domain;
using TerminkoBackend.Infrastructure.Persistence;

namespace TerminkoBackend.Infrastructure.Jobs;

/// <summary>
/// Creates the upcoming sessions for active schedules, <see cref="SessionGeneratorOptions.HorizonDays"/> ahead.
/// Safe to run any number of times: existing sessions (including cancelled ones) are skipped.
/// It only ever adds sessions; it never changes or removes existing ones.
/// </summary>
public class SessionGenerator(
    AppDbContext db,
    TimeProvider timeProvider,
    IOptions<SessionGeneratorOptions> options,
    ILogger<SessionGenerator> logger)
{
    /// <param name="scheduleId">Only this schedule (e.g. right after it was created), or all when null.</param>
    /// <returns>Number of sessions created.</returns>
    public async Task<int> GenerateAsync(Guid? scheduleId = null, CancellationToken cancellationToken = default)
    {
        DateTime utcNow = timeProvider.GetUtcNow().UtcDateTime;

        List<ScheduleWithTimeZone> schedules = await db.Schedules
            .Where(s => s.IsActive && (scheduleId == null || s.Id == scheduleId))
            .Join(db.Groups,
                s => s.GroupId,
                g => g.Id,
                (s, g) => new ScheduleWithTimeZone(s, g.TimeZoneId))
            .ToListAsync(cancellationToken);

        if (schedules.Count == 0)
            return 0;

        List<Session> candidates = [];
        foreach (ScheduleWithTimeZone item in schedules)
        {
            try
            {
                candidates.AddRange(CreateCandidates(item.Schedule, item.TimeZoneId, utcNow));
            }
            catch (Exception ex)
            {
                // One broken schedule must not stop the others.
                logger.LogError(ex, "Could not generate sessions for schedule {ScheduleId}", item.Schedule.Id);
            }
        }

        List<Guid> scheduleIds = schedules.Select(s => s.Schedule.Id).ToList();

        // Includes cancelled sessions, so a cancelled session is never recreated.
        List<ExistingSession> existingSessions = await db.Sessions
            .Where(s => s.ScheduleId != null
                        && scheduleIds.Contains(s.ScheduleId.Value)
                        && s.StartsAtUtc > utcNow)
            .Select(s => new ExistingSession(s.ScheduleId!.Value, s.StartsAtUtc))
            .ToListAsync(cancellationToken);

        HashSet<ExistingSession> existing = existingSessions.ToHashSet();

        List<Session> missing = candidates
            .Where(c => !existing.Contains(new ExistingSession(c.ScheduleId!.Value, c.StartsAtUtc)))
            .ToList();

        if (missing.Count == 0)
            return 0;

        db.Sessions.AddRange(missing);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Another instance created (some of) the same sessions at the same moment.
            // Nothing is lost: the next run fills in whatever is still missing.
            logger.LogWarning("Session generation hit a duplicate; another run was probably in progress. Will retry on next run.");
            db.ChangeTracker.Clear();
            return 0;
        }

        return missing.Count;
    }

    private IEnumerable<Session> CreateCandidates(Schedule schedule, string timeZoneId, DateTime utcNow)
    {
        TimeZoneInfo timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);

        // "Today" is the group's local date, not the UTC date.
        DateOnly today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utcNow, timeZone));
        DateOnly lastDate = today.AddDays(options.Value.HorizonDays);

        for (DateOnly date = today; date <= lastDate; date = date.AddDays(1))
        {
            if (date.DayOfWeek != schedule.DayOfWeek)
                continue;

            Session session = schedule.CreateSession(date, timeZone);

            // Today's session may already be over.
            if (session.StartsAtUtc > utcNow)
                yield return session;
        }
    }

    private sealed record ScheduleWithTimeZone(Schedule Schedule, string TimeZoneId);

    private readonly record struct ExistingSession(Guid ScheduleId, DateTime StartsAtUtc);
}
