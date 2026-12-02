using TerminkoBackend.Domain;

namespace TerminkoBackend.Features.Schedules;

/// <param name="DayOfWeek">"Monday" … "Sunday".</param>
/// <param name="StartTime">Local time in the group's time zone, e.g. "20:00".</param>
/// <param name="DurationMinutes">e.g. 90.</param>
public record ScheduleRequest(
    DayOfWeek DayOfWeek,
    TimeOnly StartTime,
    int DurationMinutes,
    string Location,
    int Capacity);

public record ScheduleResponse(
    Guid Id,
    DayOfWeek DayOfWeek,
    TimeOnly StartTime,
    int DurationMinutes,
    string Location,
    int Capacity,
    bool IsActive)
{
    public static ScheduleResponse From(Schedule schedule) => new(
        schedule.Id,
        schedule.DayOfWeek,
        schedule.StartTime,
        (int)schedule.Duration.TotalMinutes,
        schedule.Location,
        schedule.Capacity,
        schedule.IsActive);
}
