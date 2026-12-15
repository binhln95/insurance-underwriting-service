using UnderwritingService.Application.Common.Interfaces;

namespace UnderwritingService.Infrastructure.Services;

internal sealed class DateTimeProvider : IDateTimeProvider
{
    public DateTime UtcNow => DateTime.UtcNow;
}
