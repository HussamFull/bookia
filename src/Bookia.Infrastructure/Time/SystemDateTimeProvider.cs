using Bookia.Application.Abstractions.Time;

namespace Bookia.Infrastructure.Time;

/// <summary>
/// System clock implementation returning UTC time.
/// </summary>
internal sealed class SystemDateTimeProvider : IDateTimeProvider
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
