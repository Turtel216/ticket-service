namespace Ticketing.Application.Common;

/// <summary>
/// Database names of the unique indexes a handler turns into an error code.
/// The entity configurations name the indexes from here, so the two cannot drift apart.
/// </summary>
public static class UniqueIndexes
{
    /// <summary>One account per normalized email: <c>email_taken</c>.</summary>
    public const string UsersEmail = "ux_users_email";
    /// <summary>One Active or Confirming hold per user and event: <c>open_hold_exists</c>.</summary>
    public const string HoldsUserEventOpen = "ux_holds_user_event_open";

}


