namespace Ticketing.Application.Common;

/// <summary>
/// Someone else changed a row between this unit of work reading it and writing it back, so the whole
/// write was rolled back. Infrastructure throws it in place of the providers
/// exception, so handlers never see EF Core's or Npgsqls types.
/// </summary>
/// <remarks>Never retry a seat conflict: it means another request got the seat.</remarks>
public sealed class ConcurrencyConflictException : Exception
{
    private const string DefaultMessage = "Another write changed the data since it was read; nothing was saved.";

    public ConcurrencyConflictException()
        : this(DefaultMessage)
    {
    }

    public ConcurrencyConflictException(string message)
        : this(message, null)
    {
    }

    public ConcurrencyConflictException(Exception? innerException)
        : this(DefaultMessage, innerException)
    {
    }

    public ConcurrencyConflictException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}
