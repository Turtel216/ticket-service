using System.Buffers.Text;
using System.Globalization;
using System.Text;
using Ticketing.Domain.Common;

namespace Ticketing.Application.Events.ListEvents;

/// <summary>
/// Where a page ended: the sort key (start, then ID) of its last event. Travels as an opaque base64url
/// token, so clients pass it back without depending on what is inside.
/// </summary>
internal sealed record EventCursor(DateTimeOffset StartsAt, Guid Id)
{
    private static readonly DomainError _invalid = DomainError.Validation("The cursor is not one this API issued.");

    public static EventCursor After(EventSummary last) => new(last.StartsAt, last.Id);

    public static Result<EventCursor> Decode(string token) =>
        Base64Url.IsValid(token) && Encoding.UTF8.GetString(Base64Url.DecodeFromChars(token)).Split(':') is [var ticks, var id]
            && long.TryParse(ticks, NumberStyles.None, CultureInfo.InvariantCulture, out var utcTicks)
            && utcTicks <= DateTimeOffset.MaxValue.UtcTicks
            && Guid.TryParseExact(id, "N", out var guid)
            ? new EventCursor(new DateTimeOffset(utcTicks, TimeSpan.Zero), guid)
            : _invalid;

    public string Encode() =>
        Base64Url.EncodeToString(Encoding.UTF8.GetBytes(
            string.Create(CultureInfo.InvariantCulture, $"{StartsAt.UtcTicks}:{Id:N}")));
}
