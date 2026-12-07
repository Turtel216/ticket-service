using Ticketing.Domain.Common;

namespace Ticketing.Application.Common;

public static class ApplicationErrors
{
    /// <summary>
    /// An unknown ID, or a resource the caller does not own, both look the same, so IDs cannot be probed.
    /// </summary>
    public static DomainError NotFound { get; } = new(ApplicationErrorCodes.NotFound, "The resource does not exist.");
}
