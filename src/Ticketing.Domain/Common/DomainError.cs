namespace Ticketing.Domain.Common;

/// <summary>
/// An expected failure, carried as a value inside <see cref="Result{T}"/>.
/// Not sealed: errors with extra data (such as the seat IDs a hold lost) derive from it.
/// </summary>
public record DomainError(string Code, string Message)
{
    public static DomainError Validation(string message) => new(ErrorCodes.ValidationFailed, message);
}
