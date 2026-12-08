namespace Ticketing.Application.Auth.SeedAdmin;

public enum AdminSeedOutcome
{
    Created,

    /// <summary>An account with the email exists already, whatever its role; it is left untouched.</summary>
    AlreadyExists,
}
