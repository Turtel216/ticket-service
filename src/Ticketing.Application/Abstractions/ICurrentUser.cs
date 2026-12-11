namespace Ticketing.Application.Abstractions;

/// <summary>
/// The authenticated caller of the current request. Handlers take the owner of what they create or read
/// from here, never from the request body.
/// </summary>
public interface ICurrentUser
{
    /// <exception cref="InvalidOperationException">
    /// The request has no authenticated user: its endpoint is missing an authorization policy.
    /// </exception>
    Guid Id { get; }
}
