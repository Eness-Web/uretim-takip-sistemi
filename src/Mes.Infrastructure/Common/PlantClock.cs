using Mes.Application.Common;
using Microsoft.Extensions.Options;

namespace Mes.Infrastructure.Common;

internal sealed class PlantClock : IPlantClock
{
    private readonly TimeProvider _time;
    private readonly TimeZoneInfo _zone;

    public PlantClock(TimeProvider time, IOptions<PlantOptions> options)
    {
        _time = time;
        _zone = TimeZoneInfo.FindSystemTimeZoneById(options.Value.TimeZoneId);
    }

    public DateTime UtcNow => _time.GetUtcNow().UtcDateTime;

    public DateTime LocalNow => ToLocal(UtcNow);

    public DateOnly Today => DateOnly.FromDateTime(LocalNow);

    public DateTime ToLocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _zone);

    public DateTime ToUtc(DateTime local) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), _zone);
}
