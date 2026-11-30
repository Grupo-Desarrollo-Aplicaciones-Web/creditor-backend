using Creditor.Application.Common;
using Microsoft.Extensions.Configuration;

namespace Creditor.Infrastructure;

public sealed class BusinessClock(TimeProvider time, IConfiguration configuration) : IClock
{
    private readonly TimeZoneInfo zone = TimeZoneInfo.FindSystemTimeZoneById(configuration["BusinessTimeZone"] ?? "America/Lima");
    public DateTimeOffset UtcNow => time.GetUtcNow();
    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(UtcNow, zone).DateTime);
}
