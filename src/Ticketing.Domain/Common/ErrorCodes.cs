namespace Ticketing.Domain.Common;

public static class ErrorCodes
{
    public const string ValidationFailed = "validation_failed";
    public const string SeatsUnavailable = "seats_unavailable";
    public const string HoldNotActive = "hold_not_active";
    public const string EventNotOnSale = "event_not_on_sale";
    public const string OpenHoldExists = "open_hold_exists";
}
