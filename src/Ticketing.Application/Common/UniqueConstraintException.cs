namespace Ticketing.Application.Common;

public sealed class UniqueConstraintException : Exception
{
    public UniqueConstraintException()
        : this(string.Empty) { }

    public UniqueConstraintException(string constraint)
        : this(constraint, null) { }

    public UniqueConstraintException(string constraint, Exception? innerException)
        : base($"The write violates unique index '{constraint}'.", innerException) =>
        Constraint = constraint;

    /// <summary>The database name of the violated index, such as <c>ux_users_email</c>.</summary>
    public string Constraint { get; }
}


