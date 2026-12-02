using System.ComponentModel.DataAnnotations;

namespace TerminkoBackend.Infrastructure.Jobs;

public class SessionGeneratorOptions
{
    public const string SectionName = "SessionGenerator";

    /// <summary>How many days ahead sessions are created.</summary>
    [Range(1, 90)]
    public int HorizonDays { get; init; } = 14;

    /// <summary>How often the background job runs.</summary>
    [Range(typeof(TimeSpan), "00:01:00", "1.00:00:00")]
    public TimeSpan Interval { get; init; } = TimeSpan.FromHours(1);
}
